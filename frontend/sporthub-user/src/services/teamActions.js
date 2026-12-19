import teamService from './teamService';

// Creation and upload are separate requests. Never retry creation if just the logo failed.
export async function saveTeamWithLogo({ id, data, file }) {
  const response = id ? await teamService.update(id, data) : await teamService.create(data);
  if (!file) return { team: response.data, logoError: null };
  try {
    return { team: (await teamService.uploadLogo(response.data.id, file)).data, logoError: null };
  } catch (logoError) {
    return { team: response.data, logoError };
  }
}
