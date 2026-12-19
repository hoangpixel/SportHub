import { useEffect, useRef, useState } from 'react';
import { userService } from '@/services/userService';
import { normalizePhone, phoneError } from '@/services/phone.mjs';

export function useBookingContact() {
  const [phone, setPhone] = useState('');
  const [fullName, setFullName] = useState('');
  const [username, setUsername] = useState('');
  const [savedPhone, setSavedPhone] = useState(null);
  const [phoneIssue, setPhoneIssue] = useState('');
  const [ready, setReady] = useState(false);
  const [loadError, setLoadError] = useState('');
  const inputRef = useRef(null);
  useEffect(() => {
    let active = true;
    userService
      .getProfile()
      .then((profile) => {
        if (!active) return;
        const normalized = normalizePhone(profile.phone);
        setFullName(String(profile.fullName || '').trim());
        setUsername(String(profile.username || '').trim());
        setPhone(normalized || '');
        setSavedPhone(normalized);
        setReady(true);
        if (profile.phone && !normalized) setPhoneIssue('Số điện thoại không hợp lệ');
      })
      .catch(() => {
        if (active) setLoadError('Chưa tải được số điện thoại trong hồ sơ. Vui lòng tải lại trang.');
      });
    return () => {
      active = false;
    };
  }, []);
  return {
    phone,
    fullName,
    username,
    phoneIssue,
    ready,
    loadError,
    inputRef,
    changePhone(value) {
      setPhone(value);
      setPhoneIssue(phoneError(value));
    },
    touchPhone() {
      setPhoneIssue(phoneError(phone));
    },
    rejectPhone(message) {
      setPhoneIssue(message);
      setSavedPhone(null);
      inputRef.current?.focus();
    },
    validatePhone() {
      const issue = phoneError(phone);
      setPhoneIssue(issue);
      if (issue) inputRef.current?.focus();
      return !issue;
    },
    async savePhone() {
      const normalized = normalizePhone(phone);
      if (!normalized) throw new Error(phoneError(phone));
      if (normalized !== savedPhone) {
        const updated = await userService.updateBookingPhone(normalized);
        if (normalizePhone(updated.phone) !== normalized)
          throw new Error('Chưa xác nhận được số điện thoại đã lưu. Vui lòng thử lại.');
        setSavedPhone(normalized);
        window.dispatchEvent(new CustomEvent('userProfileUpdated', { detail: updated }));
      }
      setPhone(normalized);
      return normalized;
    },
  };
}
