import { useCallback } from 'react';
import UserCombobox from '@/components/shared/UserCombobox';
import { searchOpenPlayUsers } from '@/services/openPlayService';

export default function OpenPlayUserCombobox({ bookingId, ...rest }) {
  const searchFn = useCallback(
    (username, signal) => searchOpenPlayUsers(bookingId, username, signal),
    [bookingId],
  );
  return (
    <UserCombobox
      searchFn={searchFn}
      placeholder="Tìm username người chơi"
      inputPlaceholder="Nhập ít nhất 2 ký tự username..."
      ariaLabel="Chọn tài khoản theo username"
      {...rest}
    />
  );
}
