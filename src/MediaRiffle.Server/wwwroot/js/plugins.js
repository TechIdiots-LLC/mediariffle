// Plugins: their tiles on the tabs, and Admin → Plugins, where an admin adds one (a zip) and the files it needs that it
// can't include. A plugin's page is its own (/plugins/<id>/), outside this app.

import { api } from './api.js';
import { h, mount } from './dom.js';

export function pluginTiles(plugins) {
  return plugins.map(p => h('a', { class: 'tile', href: p.url, title: p.description },
    h('div', { class: 'art game' },
      h('span', { class: 'system', 'aria-hidden': 'true' }, p.name),
      p.image ? h('img', { src: p.image, alt: '', loading: 'lazy', onerror: e => e.target.remove() }) : null),
    h('div', { class: 'name' }, p.name),
    h('div', { class: 'sub' }, p.incomplete ? 'Needs files an admin adds' : 'Plays in the browser')));
}

// Whether a group takes a file, by the end of its path, as the server decides (PluginFileGroup.Match): only those are sent
const fits = (name, pattern) => new RegExp('^' + pattern.replace(/[.+?^${}()|[\]\\]/g, '\\$&').replaceAll('*', '.*') + '$', 'i').test(name);
export function takes(group, path) {
  const parts = path.split('/');
  return group.accept.some(pattern => {
    const wanted = pattern.split('/');
    return wanted.length <= parts.length && wanted.every((w, i) => fits(parts[parts.length - wanted.length + i], w));
  });
}

// onChange: a plugin came, went or was switched, so the tabs may have changed
export function adminPluginsSection(onChange) {
  const box = h('div', { class: 'card' });
  const note = h('span', { class: 'muted', role: 'status' });
  let busy = false;

  const act = async work => {
    if (busy) return;
    busy = true;
    box.inert = true;
    try { await work(); } catch (e) { note.className = 'error'; note.textContent = e.message; }
    finally { busy = false; box.inert = false; }
    await refresh();
  };
  const say = text => { note.className = 'muted'; note.textContent = text; };

  const addFiles = (plugin, group, list) => act(async () => {
    const files = [...list].map(file => ({ file, path: file.webkitRelativePath || file.name })).filter(f => takes(group, f.path));
    if (!files.length) throw new Error(`Nothing for ${group.name} in there. ${group.hint ?? ''}`);
    for (const [i, { file, path }] of files.entries()) {
      say(`${group.name}: ${i + 1} of ${files.length}, ${path.split('/').pop()}…`);
      try { await api(`/api/admin/plugins/${plugin.id}/files/${group.id}?path=${encodeURIComponent(path)}`, { method: 'POST', body: file }); }
      catch (e) { throw new Error(`${path.split('/').pop()}: ${e.message}${i ? ` (${i} added before it)` : ''}`); }
    }
    say(`Added ${files.length} file${files.length === 1 ? '' : 's'} for ${group.name}.`);
  });

  const groupRow = (p, g) => h('tr', {},
    h('td', {}, g.name, g.hint ? h('div', { class: 'muted' }, g.hint) : null),
    h('td', {}, g.files ? `${g.files} file${g.files === 1 ? '' : 's'}, ${size(g.bytes)}` : h('span', { class: g.needed ? 'error' : 'muted' }, g.needed ? 'none yet' : 'none (optional)'),
      g.files && g.missing.length ? h('div', { class: 'error' }, `Missing: ${g.missing.join(', ')}`) : null),
    h('td', {}, h('div', { class: 'row' },
      h('label', { class: 'plugin-pick' }, 'Folder ', h('input', { type: 'file', webkitdirectory: true, onchange: e => addFiles(p, g, e.target.files) })),
      h('label', { class: 'plugin-pick' }, 'Files ', h('input', { type: 'file', multiple: true, onchange: e => addFiles(p, g, e.target.files) })),
      g.files ? h('button', { class: 'secondary', onclick: () => {
        if (confirm(`Remove the ${g.files} files of ${g.name} from the server?`)) act(async () => { await api(`/api/admin/plugins/${p.id}/files/${g.id}`, { method: 'DELETE' }); say(`Removed the files of ${g.name}.`); });
      } }, 'Remove') : null)));

  const pluginBox = p => h('section', { class: 'plugin-admin' },
    h('div', { class: 'row' },
      h('h3', {}, p.name), h('span', { class: 'muted' }, p.version, p.enabled ? '' : ' (switched off)'),
      p.enabled ? h('a', { href: p.url }, 'Open') : null,
      h('button', { class: 'secondary', onclick: () => act(async () => {
        await api(`/api/admin/plugins/${p.id}/enabled`, { method: 'PUT', body: { enabled: !p.enabled } });
        say(`${p.name} is ${p.enabled ? 'off' : 'on'}.`);
        await onChange();
      }) }, p.enabled ? 'Switch off' : 'Switch on'),
      h('button', { class: 'danger', onclick: () => {
        if (confirm(`Remove ${p.name}, and the files added for it here? To keep them, switch it off instead.`)) act(async () => { await api(`/api/admin/plugins/${p.id}`, { method: 'DELETE' }); say(`Removed ${p.name}.`); await onChange(); });
      } }, 'Remove')),
    p.description ? h('p', {}, p.description) : null,
    p.groups.length ? h('table', {}, h('tr', {}, h('th', {}, 'Files it needs'), h('th', {}, 'On the server'), h('th', {}, 'Add')), p.groups.map(g => groupRow(p, g))) : null);

  async function refresh() {
    let plugins;
    try { plugins = await api('/api/admin/plugins'); }
    catch (e) { mount(box, h('p', { class: 'error' }, e.message)); return; }
    mount(box,
      h('p', { class: 'muted' }, 'A plugin is a zip that adds something to MediaRiffle, such as a game on the Games tab. Its pages run as part of this site, ' +
        'signed in as whoever opens them, so add only ones you trust. A newer zip of a plugin updates it and keeps its files.'),
      h('div', { class: 'row' }, h('label', {}, 'Add or update a plugin ', h('input', { type: 'file', accept: '.zip,application/zip', onchange: e => {
        const [file] = e.target.files;
        if (file) act(async () => { say(`Adding ${file.name}…`); say((await api('/api/admin/plugins/upload', { method: 'POST', body: file })).result); await onChange(); });
      } })), note),
      plugins.map(pluginBox));
  }
  refresh();
  return box;
}

function size(bytes) {
  if (bytes >= 1024 * 1024 * 1024) return `${(bytes / 1024 / 1024 / 1024).toFixed(1)} GB`;
  if (bytes >= 1024 * 1024) return `${(bytes / 1024 / 1024).toFixed(1)} MB`;
  return `${Math.max(1, Math.round(bytes / 1024))} KB`;
}
