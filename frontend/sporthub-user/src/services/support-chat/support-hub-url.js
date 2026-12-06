export function supportHubUrl(apiBase, override, pageUrl) {
  const explicit = override?.trim();
  const url = new URL(explicit || apiBase, pageUrl);
  if (!['http:', 'https:'].includes(url.protocol) || url.username || url.password || url.search || url.hash)
    throw new Error('Invalid Support hub URL');
  if (!explicit) url.pathname = url.pathname.replace(/\/+$/, '').replace(/\/api$/i, '') + '/hubs/support';
  return url.href;
}
