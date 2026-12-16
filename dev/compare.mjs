// Times any Puddle website, the Rust original or this one, by what the browser sees rather than by what the app logs.
//
//   node dev/compare.mjs <url> [runs]
//
// It reports, as medians over the runs, for a cold start (a new browser profile) and a warm one (a reload):
//   first paint       the first thing drawn: for this app, its splash screen
//   weather asked     the forecast request leaves: the app is running
//   weather arrived   the forecast answer is in
//   weather shown     the weather is drawn: when this app says so in the console, or else as the answer arrives,
//                     which is right for an app that is already on screen and waiting for it
// and the size of a cold start's download as sent, the busy share of the main thread, and the frames per second.
import { spawn } from 'node:child_process';
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';

const [url, runsText = '3'] = process.argv.slice(2);
const runs = Number(runsText);
const chrome = process.env.CHROME ?? [
  'C:/Program Files/Google/Chrome/Application/chrome.exe',
  '/Applications/Google Chrome.app/Contents/MacOS/Google Chrome',
  '/usr/bin/google-chrome',
].find(candidate => fs.existsSync(candidate));
const sleep = ms => new Promise(resolve => setTimeout(resolve, ms));
const median = values => [...values].sort((a, b) => a - b)[Math.floor(values.length / 2)];

async function once(port) {
  const profile = fs.mkdtempSync(path.join(os.tmpdir(), 'puddle-compare-'));
  const browser = spawn(chrome, ['--headless=new', `--remote-debugging-port=${port}`, `--user-data-dir=${profile}`,
    '--no-first-run', '--window-size=420,740', '--enable-unsafe-swiftshader', 'about:blank'], { stdio: 'ignore' });
  try {
    let target;
    for (let attempt = 0; attempt < 50 && !target; attempt++) {
      await sleep(200);
      try {
        target = (await (await fetch(`http://127.0.0.1:${port}/json`)).json()).find(page => page.type === 'page');
      } catch { /* not listening yet */ }
    }
    const socket = new WebSocket(target.webSocketDebuggerUrl);
    await new Promise(resolve => socket.addEventListener('open', resolve));
    let id = 0;
    const waiting = new Map(), requests = new Map();
    let sent = 0, files = 0, asked = null, arrived = null, up = null, shown = null;
    socket.addEventListener('message', event => {
      const message = JSON.parse(event.data);
      if (message.id) return waiting.get(message.id)?.(message.result);
      const params = message.params;
      if (message.method === 'Runtime.consoleAPICalled') {
        const text = params.args.map(arg => arg.value ?? '').join(' ');
        if (text.includes('puddle: started')) up ??= Date.now();
        if (text.includes('puddle: weather shown')) shown ??= Date.now();
        return;
      }
      if (message.method === 'Network.requestWillBeSent') {
        requests.set(params.requestId, params.request.url);
        if (params.request.url.includes('/v1/forecast')) asked ??= Date.now();
      } else if (message.method === 'Network.loadingFinished') {
        sent += params.encodedDataLength;
        files++;
        if (requests.get(params.requestId)?.includes('/v1/forecast')) arrived ??= Date.now();
      }
    });
    const send = (method, params = {}) => new Promise(resolve => {
      waiting.set(++id, resolve);
      socket.send(JSON.stringify({ id, method, params }));
    });
    const load = async how => {
      asked = arrived = up = shown = null;
      const start = Date.now();
      await how();
      for (let waited = 0; waited < 120_000 && !arrived; waited += 10) await sleep(10);
      if (!arrived) throw new Error('the forecast never arrived');
      await sleep(1500);
      const paint = (await send('Runtime.evaluate', { returnByValue: true,
        expression: `performance.getEntriesByName('first-contentful-paint')[0]?.startTime ?? performance.getEntriesByType('paint')[0]?.startTime ?? null` })).result.value;
      return { paint: paint === null ? null : Math.round(paint), asked: asked - start, arrived: arrived - start,
        up: (up ?? asked) - start, shown: Math.max(shown ?? arrived, arrived) - start };
    };

    for (const domain of ['Runtime', 'Network', 'Page', 'Performance']) await send(`${domain}.enable`);
    await send('Emulation.setDeviceMetricsOverride', { width: 420, height: 740, deviceScaleFactor: 1, mobile: false });

    const cold = await load(() => send('Page.navigate', { url }));
    const download = sent, count = files;
    const warm = await load(() => send('Page.reload'));

    const busy = async () => (await send('Performance.getMetrics')).metrics.find(metric => metric.name === 'TaskDuration').value;
    await send('Runtime.evaluate', { expression: 'window.__frames = 0; (function count() { window.__frames++; requestAnimationFrame(count); })()' });
    const before = await busy(), seconds = 5;
    await sleep(seconds * 1000);
    const after = await busy();
    const frames = (await send('Runtime.evaluate', { expression: 'window.__frames' })).result.value;
    socket.close();
    return { cold, warm, download, count, busy: (after - before) / seconds, fps: frames / seconds };
  } finally {
    browser.kill();
    await sleep(500);
    try { fs.rmSync(profile, { recursive: true, force: true, maxRetries: 5 }); } catch { /* Chrome still holds it */ }
  }
}

const results = [];
for (let run = 0; run < runs; run++) {
  results.push(await once(9360 + run));
  const last = results.at(-1);
  const times = at => `${at.paint} / ${at.asked} / ${at.arrived} / up ${at.up} / shown ${at.shown} ms`;
  console.error(`run ${run + 1}: cold ${times(last.cold)}, warm ${times(last.warm)}, ` +
    `${(last.download / 1e6).toFixed(2)} MB in ${last.count} files, ` +
    `busy ${(last.busy * 100).toFixed(0)}%, ${last.fps.toFixed(0)} fps`);
}
const start = which => ({
  firstPaint: median(results.map(r => r[which].paint)),
  weatherAsked: median(results.map(r => r[which].asked)),
  weatherArrived: median(results.map(r => r[which].arrived)),
  appUp: median(results.map(r => r[which].up)),
  weatherShown: median(results.map(r => r[which].shown)),
});
console.log(JSON.stringify({
  url, runs,
  coldStartMs: start('cold'),
  warmStartMs: start('warm'),
  download: { files: median(results.map(r => r.count)), megabytesAsSent: +(median(results.map(r => r.download)) / 1e6).toFixed(2) },
  running: { mainThreadBusyPercent: +(median(results.map(r => r.busy)) * 100).toFixed(1), framesPerSecond: +median(results.map(r => r.fps)).toFixed(1) },
}, null, 2));
