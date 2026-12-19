import { expect, it, vi } from 'vitest';
import { render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import CrudFormDialog from './crud-form-dialog';
import Swal from 'sweetalert2';
vi.mock('sweetalert2', () => ({ default: { fire: vi.fn().mockResolvedValue({ isConfirmed: true }) } }));

it('keeps validation errors visible and closes after a successful save', async () => {
  const content = <input aria-label="Tên" defaultValue="Sân A" />;
  const { rerender } = render(<CrudFormDialog title="Sửa sân">{content}</CrudFormDialog>);
  expect(screen.queryByRole('dialog')).toBeNull();
  await userEvent.click(screen.getByRole('button', { name: 'Sửa sân' }));
  expect(screen.getByRole('dialog')).toBeTruthy();
  rerender(<CrudFormDialog title="Sửa sân" busy>{content}</CrudFormDialog>);
  await userEvent.keyboard('{Escape}');
  expect(screen.getByRole('dialog')).toBeTruthy();
  rerender(<CrudFormDialog title="Sửa sân" error="Trùng tên sân">{content}</CrudFormDialog>);
  await waitFor(() => expect(Swal.fire).toHaveBeenCalledWith(expect.objectContaining({ text: 'Trùng tên sân', icon: 'error' })));
  expect(screen.getByLabelText('Tên').value).toBe('Sân A');
  rerender(<CrudFormDialog title="Sửa sân" busy>{content}</CrudFormDialog>);
  rerender(<CrudFormDialog title="Sửa sân">{content}</CrudFormDialog>);
  await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());
});

it('opens an edit request and calls dismissal when cancelled', async () => {
  const dismiss = vi.fn();
  const { rerender } = render(<CrudFormDialog title="Đội" onDismiss={dismiss}><input /></CrudFormDialog>);
  rerender(<CrudFormDialog title="Đội" openKey={12} onDismiss={dismiss}><input /></CrudFormDialog>);
  expect(screen.getByRole('dialog')).toBeTruthy();
  await userEvent.keyboard('{Escape}');
  await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());
  expect(dismiss).toHaveBeenCalledTimes(1);
});
