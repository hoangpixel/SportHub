import { readFileSync, writeSync } from 'node:fs';
import { createRequire, registerHooks, syncBuiltinESMExports } from 'node:module';
import net from 'node:net';
import dgram from 'node:dgram';
import { transformSync } from '@babel/core';
import React, { act } from 'react';
import { createRoot } from 'react-dom/client';
import { JSDOM } from 'jsdom';

// Test-only preload: NODE_OPTIONS="--import=<absolute file URL of this helper>" npm test.
// Preload is required BEFORE test imports resolve Vite. No production config/module is edited.
// Vite 8 separates server.ws from server.hmr; middlewareMode alone still permits WS :24678.
const testRoot = new URL('../', import.meta.url).href;
const bridge = Symbol.for('SportHub.OfflineViteHarness');
let listenerAttempts = 0, connectionAttempts = 0, viteInstances = 0;
function blocked(kind) {
  if (kind === 'listener') listenerAttempts++; else connectionAttempts++;
  throw new Error('Offline test attempted forbidden network ' + kind + '.');
}
// Guards fail BEFORE calling any native bind/connect, including attempts caught by a library.
net.Server.prototype.listen = function () { return blocked('listener'); };
net.Socket.prototype.connect = function () { return blocked('connection'); };
dgram.Socket.prototype.bind = function () { return blocked('listener'); };
dgram.Socket.prototype.connect = function () { return blocked('connection'); };
syncBuiltinESMExports();
export const offlineHarnessStats = () => ({ listenerAttempts, connectionAttempts, viteInstances });
globalThis[bridge] = async (create, options = {}) => {
  const server = await create({ configLoader: 'native', ...options, envDir: false,
    resolve: { preserveSymlinks: true, ...options.resolve },
    server: { ...options.server, middlewareMode: true, hmr: false, ws: false } });
  viteInstances++;
  if (server.httpServer !== null || server.config.server.ws !== false ||
      server.config.server.middlewareMode !== true || server.config.envDir !== false) {
    await server.close(); throw new Error('Offline Vite configuration was overridden.');
  }
  return server;
};
registerHooks({ resolve(specifier, context, nextResolve) {
  if (specifier !== 'vite' || !context.parentURL?.startsWith(testRoot)) return nextResolve(specifier, context);
  const original = nextResolve(specifier, context).url;
  // Re-export installed Vite; only createServer gets test-only offline configuration.
  const source = 'export * from ' + JSON.stringify(original) + ';' +
    'import {createServer as actual} from ' + JSON.stringify(original) + ';' +
    'export const createServer=(options)=>globalThis[Symbol.for("SportHub.OfflineViteHarness")](actual,options);';
  return { url: 'data:text/javascript,' + encodeURIComponent(source), shortCircuit: true };
} });
process.on('exit', () => {
  // Grandchild `node -e` probes may return machine-readable JSON on stdout.
  // Emit normal receipts only for test entrypoints; a blocked probe still reports and fails.
  if (process.argv[1]?.endsWith('.test.mjs') || listenerAttempts || connectionAttempts)
    writeSync(process.argv[1]?.endsWith('.test.mjs') ? 1 : 2,
      '# SPORTHUB_OFFLINE ' + JSON.stringify(offlineHarnessStats()) + '\n');
  if (listenerAttempts || connectionAttempts) process.exitCode = 1;
});

const require = createRequire(import.meta.url);
export const element = React.createElement;
export const wrapper = ({ children }) => element('div', null, children);
export const icons = new Proxy({}, { get: () => () => null });

export function loadComponent(path, mocks) {
  const { code } = transformSync(readFileSync(new URL(`../../src/${path}`, import.meta.url), 'utf8'), {
    filename: path, babelrc: false, configFile: false,
    plugins: [['@babel/plugin-transform-react-jsx', { runtime: 'automatic' }], '@babel/plugin-transform-modules-commonjs'],
  });
  const module = { exports: {} };
  new Function('require', 'module', 'exports', code)(name => {
    if (Object.hasOwn(mocks, name)) return mocks[name];
    if (name === '@/components/ui/select2') return loadComponent('components/ui/select2.jsx', {
      jquery: require('jquery'), select2: require('select2'),
      'select2/dist/css/select2.css': {}, './select2.css': {},
    });
    if (name.startsWith('react')) return require(name);
    throw new Error(`Unmocked component dependency: ${name}`);
  }, module, module.exports);
  return module.exports;
}

export async function render(Component, props = {}) {
  const dom = new JSDOM('<!doctype html><html><body><div id="root"></div></body></html>', { url: 'http://localhost/' });
  const previous = new Map();
  for (const [key, value] of Object.entries({ window: dom.window, document: dom.window.document,
    navigator: dom.window.navigator, HTMLElement: dom.window.HTMLElement, IS_REACT_ACT_ENVIRONMENT: true })) {
    previous.set(key, Object.getOwnPropertyDescriptor(globalThis, key));
    Object.defineProperty(globalThis, key, { value, configurable: true, writable: true });
  }
  dom.window.HTMLElement.prototype.scrollTo = () => {};
  const container = dom.window.document.getElementById('root');
  const root = createRoot(container);
  await act(async () => { root.render(element(Component, props)); });
  return { container, window: dom.window,
    async event(target, type, options = {}) {
      const EventType = type.startsWith('mouse') ? dom.window.MouseEvent : dom.window.Event;
      await act(async () => { target.dispatchEvent(new EventType(type, { bubbles: true, cancelable: true, ...options })); });
    },
    async flush() { await act(async () => { await new Promise(resolve => setTimeout(resolve, 0)); }); },
    async cleanup() {
      await act(async () => root.unmount());
      dom.window.close();
      for (const [key, descriptor] of previous) {
        if (descriptor) Object.defineProperty(globalThis, key, descriptor);
        else delete globalThis[key];
      }
    },
  };
}
