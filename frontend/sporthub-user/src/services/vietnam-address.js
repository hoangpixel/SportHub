const requests = new Map();
const apiUrl = 'https://provinces.open-api.vn/api/v1';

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

export async function getVietnamProvinces() {
  const path = '/?depth=2';
  const data = await getAddressData(path);
  if (
    !Array.isArray(data) ||
    !data.length ||
    data.some((item) => !item.name || !item.code || !Array.isArray(item.districts))
  ) {
    requests.delete(path);
    throw new Error('Dữ liệu tỉnh/thành phố không hợp lệ');
  }
  return data;
}

export async function getVietnamWards(districtCode) {
  if (!/^\d+$/.test(String(districtCode))) throw new Error('Mã quận/huyện không hợp lệ');
  const path = '/d/' + districtCode + '?depth=2';
  const data = await getAddressData(path);
  if (
    !Array.isArray(data?.wards) ||
    !data.wards.length ||
    data.wards.some((item) => !item.name || !item.code)
  ) {
    requests.delete(path);
    throw new Error('Dữ liệu phường/xã không hợp lệ');
  }
  return data.wards;
}
