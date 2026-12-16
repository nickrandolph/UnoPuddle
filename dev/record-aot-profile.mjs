// Records the AOT profile: which methods Puddle runs while it starts and is used.
// A release build then compiles those methods ahead of time and leaves the rest to the interpreter.
//
//   dotnet publish UnoPuddle/UnoPuddle.csproj -c Release -f net11.0-browserwasm
//       -p:TargetFrameworksOverride=net11.0-browserwasm -p:UnoGenerateAotProfile=true -o <folder>
//   (serve <folder>/wwwroot)
//   node dev/record-aot-profile.mjs http://127.0.0.1:8802/ [where to write it]
//
// Record it again after a change to what runs at startup, or after moving to another version of Uno.
import { spawn } from 'node:child_process';
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';

const [url, output = 'UnoPuddle/Platforms/WebAssembly/aot.profile'] = process.argv.slice(2);
const chrome = process.env.CHROME ?? [
  'C:/Program Files/Google/Chrome/Application/chrome.exe',
  '/Applications/Google Chrome.app/Contents/MacOS/Google Chrome',
  '/usr/bin/google-chrome',
].find(candidate => fs.existsSync(candidate));
const sleep = ms => new Promise(resolve => setTimeout(resolve, ms));

const profile = fs.mkdtempSync(path.join(os.tmpdir(), 'puddle-profile-'));
const browser = spawn(chrome, ['--headless=new', '--remote-debugging-port=9350', `--user-data-dir=${profile}`,
  '--no-first-run', '--window-size=420,740', '--enable-unsafe-swiftshader', 'about:blank'], { stdio: 'ignore' });
try {
  let target;
  for (let attempt = 0; attempt < 50 && !target; attempt++) {
    await sleep(200);
    try {
      target = (await (await fetch('http://127.0.0.1:9350/json')).json()).find(page => page.type === 'page');
    } catch { /* not listening yet */ }
  }
  const socket = new WebSocket(target.webSocketDebuggerUrl);
  await new Promise(resolve => socket.addEventListener('open', resolve));
  let id = 0;
  const waiting = new Map(), lines = [];
  socket.addEventListener('message', event => {
    const message = JSON.parse(event.data);
    if (message.id) return waiting.get(message.id)?.(message.result);
    if (message.method === 'Runtime.consoleAPICalled') {
      lines.push(message.params.args.map(arg => arg.value ?? '').join(' '));
    }
  });
  const send = (method, params = {}) => new Promise(resolve => {
    waiting.set(++id, resolve);
    socket.send(JSON.stringify({ id, method, params }));
  });
  const line = async (text, limit = 180_000) => {
    for (const start = Date.now(); Date.now() - start < limit; await sleep(50)) {
      if (lines.some(entry => entry.includes(text))) return;
    }
    throw new Error(`"${text}" was never printed`);
  };
  const tap = async (x, y) => {
    for (const type of ['mousePressed', 'mouseReleased']) {
      await send('Input.dispatchMouseEvent', { type, x, y, button: 'left', clickCount: 1 });
    }
    await sleep(700);
  };
  const key = async (name, code) => {
    for (const type of ['keyDown', 'keyUp']) {
      await send('Input.dispatchKeyEvent', { type, key: name, code: name, windowsVirtualKeyCode: code });
    }
    await sleep(700);
  };

  for (const domain of ['Runtime', 'Page']) await send(`${domain}.enable`);
  await send('Emulation.setDeviceMetricsOverride', { width: 420, height: 740, deviceScaleFactor: 1, mobile: false });
  // The profile arrives as a download of a blob: keep hold of the blob instead.
  await send('Page.addScriptToEvaluateOnNewDocument', { source: `
    const make = URL.createObjectURL;
    URL.createObjectURL = function (blob) { window.__saved = blob; return make.call(URL, blob); };` });

  await send('Page.navigate', { url });
  await line('puddle: weather shown');
  await sleep(2000);

  // Use everything once: each outfit, the units, a search by typing, picking a suggestion, and a search that fails.
  for (let outfit = 0; outfit < 8; outfit++) await tap(300, 250);
  await tap(385, 36);
  await tap(385, 36);
  for (const [text, finish] of [['Par', 'pick'], ['Tokyo', 'enter'], ['qqqqzzzz', 'enter'], ['x', 'escape']]) {
    await tap(150, 36);
    await send('Input.insertText', { text });
    await sleep(2500);
    if (finish === 'pick') await tap(150, 84);
    if (finish === 'enter') await key('Enter', 13);
    if (finish === 'escape') await key('Escape', 27);
    await sleep(2500);
  }
  await send('Emulation.setDeviceMetricsOverride', { width: 900, height: 600, deviceScaleFactor: 1, mobile: false });
  await sleep(1500);

  const saved = await send('Runtime.evaluate', { awaitPromise: true, returnByValue: true, expression: `(async () => {
    // The bootstrapper saves the profile on Shift+Alt+P.
    window.__saved = null;
    document.dispatchEvent(new KeyboardEvent('keydown', { shiftKey: true, altKey: true, code: 'KeyP' }));
    for (let waited = 0; waited < 300 && !window.__saved; waited++) await new Promise(resolve => setTimeout(resolve, 100));
    if (!window.__saved) return 'nothing was saved';
    const bytes = new Uint8Array(await window.__saved.arrayBuffer());
    let text = '';
    for (let at = 0; at < bytes.length; at += 0x8000) text += String.fromCharCode(...bytes.subarray(at, at + 0x8000));
    return 'data:' + btoa(text);
  })()` });
  const value = saved.result?.value ?? JSON.stringify(saved);
  if (!value.startsWith('data:')) throw new Error(value);
  fs.writeFileSync(output, Buffer.from(value.slice(5), 'base64'));
  console.log(`wrote ${output}: ${fs.statSync(output).size} bytes`);
  console.log(lines.filter(entry => entry.startsWith('puddle:')).join(', '));
  socket.close();
} finally {
  browser.kill();
  await sleep(500);
  try { fs.rmSync(profile, { recursive: true, force: true, maxRetries: 5 }); } catch { /* Chrome still holds it */ }
}
