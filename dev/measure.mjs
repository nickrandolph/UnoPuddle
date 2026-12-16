// Times Puddle's website in headless Chrome, through the DevTools protocol. Needs Node 22+ and Chrome.
//
//   node dev/measure.mjs http://127.0.0.1:8802/UnoPuddle/ [site folder] [runs] [cpu slowdown]
//
// It reports, as medians over the runs:
//   cold start     a new browser profile: time until the app is up, and until the weather is on show
//   warm start     the same after a reload, with the files in the browser's cache
//   download       what a cold start fetches, as sent (and gzipped, as GitHub Pages sends it, given the site folder)
//   running        with the rainy scene on show: how busy the main thread is, and the frames per second
import { spawn } from 'node:child_process';
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import zlib from 'node:zlib';

const [url, siteFolder, runsText = '3', slowdownText = '1'] = process.argv.slice(2);
const runs = Number(runsText), slowdown = Number(slowdownText);
const chrome = process.env.CHROME ?? [
  'C:/Program Files/Google/Chrome/Application/chrome.exe',
  '/Applications/Google Chrome.app/Contents/MacOS/Google Chrome',
  '/usr/bin/google-chrome',
].find(candidate => fs.existsSync(candidate));
const sleep = ms => new Promise(resolve => setTimeout(resolve, ms));
const median = values => [...values].sort((a, b) => a - b)[Math.floor(values.length / 2)];

async function once(port) {
  const profile = fs.mkdtempSync(path.join(os.tmpdir(), 'puddle-measure-'));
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
    const waiting = new Map(), lines = [], fetched = new Map();
    let sent = 0;
    socket.addEventListener('message', event => {
      const message = JSON.parse(event.data);
      if (message.id) return waiting.get(message.id)?.(message.result);
      if (message.method === 'Runtime.consoleAPICalled') {
        lines.push({ at: Date.now(), text: message.params.args.map(arg => arg.value ?? '').join(' ') });
      } else if (message.method === 'Network.responseReceived') {
        fetched.set(message.params.requestId, message.params.response.url);
      } else if (message.method === 'Network.loadingFinished') {
        sent += message.params.encodedDataLength;
      }
    });
    const send = (method, params = {}) => new Promise(resolve => {
      waiting.set(++id, resolve);
      socket.send(JSON.stringify({ id, method, params }));
    });
    const line = async (text, since, limit = 120_000) => {
      for (const start = Date.now(); Date.now() - start < limit; await sleep(10)) {
        const found = lines.find(entry => entry.at >= since && entry.text.includes(text));
        if (found) return found.at - since;
      }
      throw new Error(`"${text}" was never printed`);
    };

    for (const domain of ['Runtime', 'Network', 'Page', 'Performance']) await send(`${domain}.enable`);
    await send('Emulation.setDeviceMetricsOverride', { width: 420, height: 740, deviceScaleFactor: 1, mobile: false });
    if (slowdown > 1) await send('Emulation.setCPUThrottlingRate', { rate: slowdown });

    let start = Date.now();
    await send('Page.navigate', { url });
    const coldUp = await line('puddle: started', start);
    const coldWeather = await line('puddle: weather shown', start);
    await sleep(1500);
    const download = sent;
    const urls = [...new Set(fetched.values())];

    start = Date.now();
    await send('Page.reload');
    const warmUp = await line('puddle: started', start);
    const warmWeather = await line('puddle: weather shown', start);
    await sleep(1000);

    // Tap Puddle until the rainy outfit is on: it has the most going on.
    let clicked = Date.now();
    for (let taps = 0; taps < 8 && !lines.some(entry => entry.at >= start && entry.text.includes('dressed for Rainy')); taps++) {
      clicked = Date.now();
      for (const type of ['mousePressed', 'mouseReleased']) {
        await send('Input.dispatchMouseEvent', { type, x: 300, y: 250, button: 'left', clickCount: 1 });
      }
      await sleep(400);
    }
    await sleep(1000);
    const busy = async () => (await send('Performance.getMetrics')).metrics.find(metric => metric.name === 'TaskDuration').value;
    await send('Runtime.evaluate', { expression: 'window.__frames = 0; (function count() { window.__frames++; requestAnimationFrame(count); })()' });
    const before = await busy(), seconds = 5;
    await sleep(seconds * 1000);
    const after = await busy();
    const frames = (await send('Runtime.evaluate', { expression: 'window.__frames' })).result.value;
    socket.close();
    return { coldUp, coldWeather, warmUp, warmWeather, download, urls, busy: (after - before) / seconds, fps: frames / seconds };
  } finally {
    browser.kill();
    await sleep(500);
    try { fs.rmSync(profile, { recursive: true, force: true, maxRetries: 5 }); } catch { /* Chrome still holds it */ }
  }
}

const results = [];
for (let run = 0; run < runs; run++) {
  results.push(await once(9333 + run));
  const last = results.at(-1);
  console.error(`run ${run + 1}: cold ${last.coldUp} / ${last.coldWeather} ms, warm ${last.warmUp} / ${last.warmWeather} ms, ` +
    `busy ${(last.busy * 100).toFixed(0)}%, ${last.fps.toFixed(0)} fps`);
}

let gzipped = null;
if (siteFolder) {
  gzipped = 0;
  const base = new URL(url);
  for (const fetchedUrl of results[0].urls) {
    const at = new URL(fetchedUrl);
    if (at.origin !== base.origin) continue;
    let file = path.join(siteFolder, decodeURIComponent(at.pathname.slice(base.pathname.length)) || 'index.html');
    if (file.endsWith(path.sep) || !path.extname(file)) file = path.join(file, 'index.html');
    if (fs.existsSync(file)) gzipped += zlib.gzipSync(fs.readFileSync(file)).length;
  }
}
const megabytes = bytes => +(bytes / 1e6).toFixed(2);
console.log(JSON.stringify({
  runs, cpuSlowdown: slowdown,
  coldStartMs: { appUp: median(results.map(r => r.coldUp)), weatherShown: median(results.map(r => r.coldWeather)) },
  warmStartMs: { appUp: median(results.map(r => r.warmUp)), weatherShown: median(results.map(r => r.warmWeather)) },
  downloadMB: { files: results[0].urls.length, asSent: megabytes(median(results.map(r => r.download))), gzipped: gzipped && megabytes(gzipped) },
  running: { mainThreadBusyPercent: +(median(results.map(r => r.busy)) * 100).toFixed(1), framesPerSecond: +median(results.map(r => r.fps)).toFixed(1) },
}, null, 2));
