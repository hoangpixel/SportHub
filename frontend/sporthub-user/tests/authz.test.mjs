import test from 'node:test';
import assert from 'node:assert/strict';
import { getAuthClaims, isAuthenticated, hasPermission, hasRole } from '../src/services/authz.js';

const storage = new Map();
globalThis.localStorage = { getItem: key => storage.get(key) ?? null };
const jwt = claims => `e30.${Buffer.from(JSON.stringify(claims)).toString('base64url')}.signature`;
const setToken = claims => { storage.clear(); storage.set('accessToken', jwt(claims)); };

test('missing/malformed token is anonymous', () => {
  storage.clear(); assert.equal(isAuthenticated(), false);
  storage.set('accessToken', 'invalid'); assert.equal(isAuthenticated(), false);
});
test('expired/missing expiry token is anonymous', () => {
  setToken({ exp: Date.now() / 1000 - 1, role: 'ADMIN' });
  assert.equal(hasRole(['ADMIN']), false);
  setToken({ role: 'ADMIN' }); assert.equal(isAuthenticated(), false);
});
test('future token is anonymous', () => {
  setToken({ exp: Date.now() / 1000 + 7200, nbf: Date.now() / 1000 + 3600 });
  assert.equal(isAuthenticated(), false);
});
test('valid .NET claims normalize roles and permission arrays', () => {
  setToken({ exp: Date.now() / 1000 + 60, nameid: '42', role: ['USER', 'STAFF'], permission: ['VIEW_USERS', 'VIEW_SPORTS'] });
  assert.equal(getAuthClaims().userId, '42');
  assert.equal(hasRole(['ROLE_STAFF']), true);
  assert.equal(hasPermission(['VIEW_USERS', 'VIEW_SPORTS'], true), true);
  assert.equal(hasPermission('MANAGE_ROLE_PERMISSIONS'), false);
});
test('single permission string works', () => {
  setToken({ exp: Date.now() / 1000 + 60, role: 'USER', permission: 'VIEW_SPORTS' });
  assert.equal(hasPermission('VIEW_SPORTS'), true);
});
test('stale stored roles/permissions cannot expand token hints', () => {
  setToken({ exp: Date.now() / 1000 + 60, role: 'USER' });
  storage.set('user', JSON.stringify({ roles: ['ADMIN'], permissions: ['MANAGE_ROLE_PERMISSIONS'] }));
  assert.equal(hasRole(['ADMIN']), false);
  assert.equal(hasPermission('MANAGE_ROLE_PERMISSIONS'), false);
});
