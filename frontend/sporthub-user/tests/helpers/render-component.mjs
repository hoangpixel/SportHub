import { readFileSync } from 'node:fs';
import { createRequire } from 'node:module';
import { transformSync } from '@babel/core';
import React, { act } from 'react';
import { createRoot } from 'react-dom/client';
import { JSDOM } from 'jsdom';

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
