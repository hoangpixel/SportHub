const requests = new Map();
const apiUrl = 'https://provinces.open-api.vn/api';

async function getAddressData(path) {
  if (!requests.has(path)) {
    const request = (async () => {
      const controller = new AbortController();
      const timeout = setTimeout(() => controller.abort(), 15000);
      try {
        const response = await fetch(apiUrl + path, { signal: controller.signal });
        if (!response.ok) throw new Error('Không thể tải dữ liệu địa chỉ');
        return await response.json();
      } finally {
        clearTimeout(timeout);
      }
    })().catch((error) => {
      requests.delete(path);
      throw error;
    });
    requests.set(path, request);
  }
  return requests.get(path);
}

export async function getCurrentVietnamProvinces() {
  const path = '/v2/';
  const data = await getAddressData(path);
  if (!Array.isArray(data) || !data.length || data.some(item => !item.name || !item.code)) {
    requests.delete(path);
    throw new Error('Dữ liệu tỉnh/thành phố không hợp lệ');
  }
  return data;
}

export async function getCurrentVietnamWards(provinceCode) {
  if (!/^\d+$/.test(String(provinceCode))) throw new Error('Mã tỉnh/thành phố không hợp lệ');
  const path = '/v2/p/' + provinceCode + '?depth=2';
  const data = await getAddressData(path);
  if (!Array.isArray(data?.wards) || !data.wards.length || data.wards.some(item => !item.name || !item.code)) {
    requests.delete(path);
    throw new Error('Dữ liệu phường/xã không hợp lệ');
  }
  return data.wards;
}
