import { expect, it, vi } from 'vitest';
import { render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import Swal from 'sweetalert2';
import SweetNotice from './sweet-notice';

vi.mock('sweetalert2', () => ({ default: { fire: vi.fn().mockResolvedValue({ isConfirmed: true }) } }));

it('deduplicates shared errors, preserves retry actions and renders outside the scrolling dialog', async () => {
  Swal.fire.mockClear();
  const retry = vi.fn();
  const content = <div data-slot="dialog-content"><SweetNotice>Không tải được sân<button onClick={retry}>Thử lại</button></SweetNotice></div>;
  const { rerender } = render(content);
  await waitFor(() => expect(Swal.fire).toHaveBeenCalledTimes(1));
  expect(Swal.fire.mock.calls[0][0].target).toBe(document.body);
  rerender(<div data-slot="dialog-content"><SweetNotice>Không tải được sân<button onClick={retry}>Thử lại</button></SweetNotice></div>);
  await userEvent.click(screen.getByRole('button', { name: 'Thử lại' }));
  expect(retry).toHaveBeenCalledTimes(1);
  expect(Swal.fire).toHaveBeenCalledTimes(1);
});

it('shows duplicate page and form messages once and renders server text as text', async () => {
  Swal.fire.mockClear();
  render(<><SweetNotice>{'<img onerror="bad()">'}</SweetNotice><SweetNotice>{'<img onerror="bad()">'}</SweetNotice></>);
  await waitFor(() => expect(Swal.fire).toHaveBeenCalledTimes(1));
  expect(Swal.fire.mock.calls[0][0].text).toBe('<img onerror="bad()">');
  expect(Swal.fire.mock.calls[0][0].html).toBeUndefined();
});
