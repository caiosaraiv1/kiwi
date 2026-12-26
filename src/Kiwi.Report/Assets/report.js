'use strict';
// Draws the series with uPlot and follows the pointer. Everything else is already in the HTML.
(() => {
  const data = JSON.parse(document.getElementById('dados').textContent);
  const color = name => getComputedStyle(document.documentElement).getPropertyValue('--' + name).trim();
  const plots = [];

  for (const chart of data.charts) {
    const box = document.querySelector('[data-chart="' + chart.id + '"]');
    const area = box.parentElement;
    const pointer = area.querySelector('.pointer');
    const tip = area.querySelector('.tip');
    // The lowest FPS also gets a faint edge, or a stutter one bucket wide would all but vanish.
    const line = (s, i) => {
      const edge = s.hidden && i === chart.series.length - 1;
      return {
        stroke: () => color(s.color) + (edge ? '55' : ''), width: edge ? 1 : s.hidden ? 0 : 2, points: { show: false },
      };
    };
    const options = {
      width: box.clientWidth, height: box.clientHeight, padding: [0, 0, 0, 0],
      legend: { show: false }, cursor: { show: false }, axes: [{ show: false }, { show: false }],
      scales: { x: { time: false, range: () => [0, data.minutes] }, y: { range: () => [chart.min, chart.max] } },
      series: [{}, ...chart.series.map(line)],
    };
    // The first series with a band is the highest, the one after it the lowest.
    const high = chart.series.findIndex(s => s.hidden);
    if (high >= 0) options.bands = [{ series: [high + 1, high + 2], fill: () => color('kiwi') + '33' }];

    const plot = new uPlot(options, [chart.x, ...chart.series.map(s => s.y)], box);
    plots.push(plot);
    new ResizeObserver(() => plot.setSize({ width: box.clientWidth, height: box.clientHeight })).observe(box);

    let at = 0;
    const show = minute => {
      at = Math.min(Math.max(minute, 0), data.minutes);
      let i = chart.x.findIndex(x => x >= at);
      if (i < 0) i = chart.x.length - 1;
      if (i > 0 && at - chart.x[i - 1] < chart.x[i] - at) i--;
      const values = chart.series.filter(s => s.name !== null).map(s =>
        (s.name ? s.name + ' ' : '') + (s.y[i] === null ? 'sem dados' : format(s.y[i], s)));
      tip.textContent = 'Minuto ' + Math.round(at) + ', ' + values.join(', ');
      pointer.hidden = tip.hidden = false;
      const x = at / data.minutes * box.clientWidth;
      pointer.style.left = Math.min(x, box.clientWidth - 1) + 'px';
      const left = x - tip.offsetWidth - 5;
      tip.style.left = (left >= 0 ? left : Math.min(x + 5, area.clientWidth - tip.offsetWidth)) + 'px';
    };
    const hide = () => { pointer.hidden = tip.hidden = true; };
    box.addEventListener('pointermove', e => {
      const r = box.getBoundingClientRect();
      show((e.clientX - r.left) / r.width * data.minutes);
    });
    box.addEventListener('pointerleave', hide);
    box.addEventListener('blur', hide);
    box.addEventListener('focus', () => show(at));
    box.addEventListener('keydown', e => {
      const step = data.minutes / (e.shiftKey ? 10 : 100);
      const to = { ArrowLeft: at - step, ArrowRight: at + step, Home: 0, End: data.minutes }[e.key];
      if (e.key === 'Escape') hide();
      if (to === undefined) return;
      e.preventDefault();
      show(to);
    });
  }

  function format(value, s) {
    return value.toFixed(s.decimals).replace('.', ',') + s.unit;
  }

  const redraw = () => plots.forEach(p => p.redraw());
  matchMedia('(prefers-color-scheme: dark)').addEventListener('change', redraw);
  matchMedia('print').addEventListener('change', redraw);
})();
