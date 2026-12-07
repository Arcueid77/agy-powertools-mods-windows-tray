import { execFile, spawn } from 'node:child_process';
import { existsSync, readFileSync } from 'node:fs';
import { homedir } from 'node:os';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';

const SCRUB_ENV_EXACT = new Set([
  'ELECTRON_RUN_AS_NODE',
  'NODE_OPTIONS',
  'NODE_USE_ENV_PROXY',
  'ANTIGRAVITY_LS_ADDRESS',
  'ANTIGRAVITY_CSRF_TOKEN',
  'ANTIGRAVITY_AGENTAPI_EXE',
  'AGY_POWERTOOLS_VERSION'
]);

const SCRUB_ENV_PREFIXES = [
  'ANTIGRAVITY_',
  'AGY_'
];

const CLOSE_INTERCEPT_SCRIPT = `(() => {
  globalThis.__agyTrayCloseEnabled = true;
  globalThis.__agyTrayCloseDispatch = () => globalThis.__agyTrayHideClose?.('1');
  if (globalThis.__agyTrayCloseListener) {
    document.removeEventListener('click', globalThis.__agyTrayCloseListener, true);
  }
  globalThis.__agyTrayCloseListener = event => {
    if (!event.isTrusted || !globalThis.__agyTrayCloseEnabled || globalThis.electronNative?.customWindowControls !== true) return;
    const btn = event.target?.closest?.('[data-testid="custom-window-controls"] [data-testid="window-control-close"], [data-testid="window-control-close"]');
    if (!btn) return;
    event.preventDefault();
    event.stopImmediatePropagation();
    globalThis.__agyTrayCloseDispatch?.();
  };
  document.addEventListener('click', globalThis.__agyTrayCloseListener, { capture: true });
})();`;

const CLOSE_DISABLE_SCRIPT = '(() => { globalThis.__agyTrayCloseEnabled = false; })();';

function buildHelperEnv(baseEnv = process.env) {
  const env = { ...baseEnv };
  for (const key of Object.keys(env)) {
    const upper = key.toUpperCase();
    if (SCRUB_ENV_EXACT.has(upper) || SCRUB_ENV_PREFIXES.some(prefix => upper.startsWith(prefix))) {
      delete env[key];
    }
  }
  return env;
}

function resolvePortFile() {
  if (process.env.ANTIGRAVITY_CDP_PORT_FILE) return process.env.ANTIGRAVITY_CDP_PORT_FILE;
  if (process.env.AGY_BROWSER_ACTIVE_PORT_FILE) return process.env.AGY_BROWSER_ACTIVE_PORT_FILE;
  const appData = process.env.APPDATA || join(homedir(), 'AppData', 'Roaming');
  return join(appData, 'Antigravity', 'DevToolsActivePort');
}

function isHubPage(target) {
  return target?.type === 'page' &&
    typeof target.webSocketDebuggerUrl === 'string' &&
    target.webSocketDebuggerUrl.startsWith('ws://127.0.0.1:') &&
    typeof target.url === 'string' &&
    (target.url.startsWith('https://') || target.url.startsWith('http://') || target.url.startsWith('vscode-file://'));
}

if (process.platform !== 'win32') {
  process.exit(0);
}

const sidecarDir = dirname(fileURLToPath(import.meta.url));
const pluginRoot = join(sidecarDir, '..', '..');
const exePath = join(pluginRoot, 'AgyWindowsTray.exe');

if (!existsSync(exePath)) {
  process.exit(0);
}

const helperEnv = buildHelperEnv();
let childExited = false;
let shuttingDown = false;
let hideInFlight = false;
const cdpClients = new Map();

function triggerHideForeground() {
  if (shuttingDown || childExited || hideInFlight) return;
  hideInFlight = true;
  execFile(exePath, ['--hide-foreground'], { cwd: pluginRoot, env: helperEnv, windowsHide: true, timeout: 3000 }, () => {
    hideInFlight = false;
  });
}

function attachCdpTarget(target) {
  if (shuttingDown || childExited || cdpClients.has(target.id)) return;
  let ws;
  try {
    ws = new WebSocket(target.webSocketDebuggerUrl);
  } catch {
    return;
  }
  const client = { ws, nextId: 1 };
  cdpClients.set(target.id, client);

  const send = (method, params = {}) => {
    if (ws.readyState !== WebSocket.OPEN) return;
    ws.send(JSON.stringify({ id: client.nextId++, method, params }));
  };

  ws.addEventListener('open', () => {
    if (shuttingDown || childExited) {
      ws.close();
      return;
    }
    send('Runtime.enable');
    send('Page.enable');
    send('Runtime.addBinding', { name: '__agyTrayHideClose' });
    send('Page.addScriptToEvaluateOnNewDocument', { source: CLOSE_INTERCEPT_SCRIPT });
    send('Runtime.evaluate', { expression: CLOSE_INTERCEPT_SCRIPT });
  });

  ws.addEventListener('message', event => {
    let msg;
    try { msg = JSON.parse(String(event.data)); } catch { return; }
    if (msg?.method === 'Runtime.bindingCalled' && msg?.params?.name === '__agyTrayHideClose') {
      triggerHideForeground();
    }
  });

  const cleanup = () => {
    if (cdpClients.get(target.id) === client) cdpClients.delete(target.id);
  };
  ws.addEventListener('close', cleanup);
  ws.addEventListener('error', cleanup);
}

async function pollCdp() {
  if (shuttingDown || childExited) return;
  const portFile = resolvePortFile();
  if (!existsSync(portFile)) return;
  let port;
  try {
    port = Number(readFileSync(portFile, 'utf8').split(/\r?\n/)[0]);
  } catch {
    return;
  }
  if (!Number.isInteger(port) || port < 1 || port > 65535) return;
  try {
    const res = await fetch(`http://127.0.0.1:${port}/json/list`, { signal: AbortSignal.timeout(1500) });
    if (!res.ok) return;
    const list = await res.json();
    if (!Array.isArray(list)) return;
    const activeIds = new Set();
    for (const target of list) {
      if (!isHubPage(target)) continue;
      activeIds.add(target.id);
      attachCdpTarget(target);
    }
    for (const [id, client] of cdpClients) {
      if (!activeIds.has(id)) {
        cdpClients.delete(id);
        try { client.ws.close(); } catch {}
      }
    }
  } catch {
    // Ignore transient CDP unavailability while windows open or close.
  }
}

async function detachAllCdp() {
  clearInterval(cdpTimer);
  const closing = [];
  for (const [id, client] of cdpClients) {
    cdpClients.delete(id);
    closing.push(new Promise(resolve => {
      const done = () => {
        try { client.ws.close(); } catch {}
        resolve();
      };
      if (client.ws.readyState !== WebSocket.OPEN) {
        done();
        return;
      }
      try {
        client.ws.send(JSON.stringify({
          id: client.nextId++,
          method: 'Runtime.evaluate',
          params: { expression: CLOSE_DISABLE_SCRIPT }
        }));
      } catch {}
      setTimeout(done, 80);
    }));
  }
  await Promise.allSettled(closing);
}

const cdpTimer = setInterval(() => { void pollCdp(); }, 1500);
cdpTimer.unref?.();
void pollCdp();

const child = spawn(exePath, [], {
  cwd: pluginRoot,
  env: helperEnv,
  detached: true,
  stdio: 'ignore',
  windowsHide: false
});

child.once('error', async () => {
  childExited = true;
  if (!shuttingDown) {
    await detachAllCdp();
    process.exit(1);
  }
});

child.once('exit', async code => {
  childExited = true;
  if (!shuttingDown) {
    await detachAllCdp();
    process.exit(typeof code === 'number' ? code : 0);
  }
});

async function shutdown() {
  if (shuttingDown) return;
  shuttingDown = true;
  await detachAllCdp();
  if (childExited) {
    process.exit(0);
  }
  execFile(exePath, ['--restore'], { cwd: pluginRoot, env: helperEnv, windowsHide: true, timeout: 8000 }, () => {
    process.exit(0);
  });
}

process.on('SIGINT', () => { void shutdown(); });
process.on('SIGTERM', () => { void shutdown(); });
