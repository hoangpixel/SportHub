import { act, render, screen, waitFor } from '@testing-library/react';
import { MemoryRouter } from 'react-router-dom';
import { afterEach, beforeEach, expect, it, vi } from 'vitest';
import api from '@/config/axiosClient';
import { OwnerOperationsProvider, useOwnerOperations } from './owner-operations';

const auth = vi.hoisted(() => ({ roles: ['ROLE_OWNER'] }));
vi.mock('@/services/authz', () => ({ getAuthClaims: () => auth }));
vi.mock('@/config/axiosClient', () => ({ default: { get: vi.fn() } }));
function Probe() { const { allowed } = useOwnerOperations(); return <button disabled={!allowed}>Thêm sân</button>; }
function mount() { return render(<MemoryRouter><OwnerOperationsProvider><Probe /></OwnerOperationsProvider></MemoryRouter>); }
beforeEach(() => { auth.roles = ['ROLE_OWNER']; api.get.mockReset(); });
afterEach(() => vi.useRealTimers());

it('blocks changes while checking and after an API failure, then unlocks only on a valid server response', async () => {
  api.get.mockRejectedValueOnce(new Error('offline'));
  mount();
  expect(screen.getByRole('button').disabled).toBe(true);
  await screen.findByText(/Không kiểm tra được quyền/);
  api.get.mockResolvedValue({ data: { allowed: true, validUntil: new Date(Date.now() + 60000).toISOString() } });
  act(() => window.dispatchEvent(new Event('focus')));
  await waitFor(() => expect(screen.getByRole('button').disabled).toBe(false));
});

it('removes operating rights at expiry while keeping the page visible', async () => {
  vi.useFakeTimers();
  api.get.mockResolvedValueOnce({ data: { allowed: true, validUntil: new Date(Date.now() + 1000).toISOString() } })
    .mockResolvedValue({ data: { allowed: false, reason: 'Hết kỳ phí.' } });
  mount();
  await act(async () => {});
  expect(screen.getByRole('button').disabled).toBe(false);
  await act(async () => vi.advanceTimersByTimeAsync(1001));
  expect(screen.getByRole('button').disabled).toBe(true);
  expect(screen.getByText('Hết kỳ phí.')).toBeTruthy();
});

it('does not restrict admin operations or request an owner entitlement for admin', () => {
  auth.roles = ['ROLE_ADMIN', 'ROLE_OWNER'];
  mount();
  expect(screen.getByRole('button').disabled).toBe(false);
  expect(api.get).not.toHaveBeenCalled();
});
