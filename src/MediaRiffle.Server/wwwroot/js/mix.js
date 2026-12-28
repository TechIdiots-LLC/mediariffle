// AI playlist (#/mix): the user says what they'd like to hear, the language model an admin set up picks from their
// music, and what it picked can be played or saved as a list. The server does it in the background, so leaving the
// page and coming back finds it again.

import { api } from './api.js';
import { h, mount } from './dom.js';
import { trackRows } from './music.js';
import { playItems } from './queue.js';

const EVERY_MS = 1500;

/**
 * `from`: { tag } | { list } | { library } | { artist }, or {} for all the music; `label` names it. Returns the page's
 * clean-up.
 */
export async function mixView(view, from, label) {
  let timer = null, stopRows = () => { }, gone = false;
  const wish = h('textarea', { rows: 3, maxlength: 500, 'aria-label': 'What you\'d like to hear',
    placeholder: 'Upbeat 90s rock for a long drive, or quiet jazz for a rainy evening. Leave it empty for a mix by your ratings.' });
  const count = h('input', { type: 'number', min: 5, max: 100, value: 25 });
  const make = h('button', { onclick: () => start() }, '✨ Make a playlist');
  const result = h('div', { role: 'status' });

  const fail = e => mount(result, h('p', { class: 'error' }, e.message));
  const start = async () => {
    try {
      make.disabled = true;
      await api('/api/mix', { method: 'POST', body: { description: wish.value, count: +count.value, from } });
      await follow();
    } catch (e) { make.disabled = false; fail(e); }
  };

  const follow = async () => {
    clearTimeout(timer);
    let mix;
    try { mix = await api('/api/mix'); }
    catch (e) {
      if (gone) return;
      make.disabled = false;
      fail(e);
      return;
    }
    if (gone) return;
    make.disabled = mix.state === 'working';
    if (mix.description && !wish.value) wish.value = mix.description;
    if (mix.state === 'working') {
      mount(result, h('div', { class: 'row' }, h('span', { class: 'muted' }, mix.step),
        h('button', { class: 'secondary', onclick: async () => { clearTimeout(timer); try { await api('/api/mix', { method: 'DELETE' }); await follow(); } catch (e) { fail(e); } } }, 'Cancel')));
      timer = setTimeout(follow, EVERY_MS);
    } else if (mix.state === 'failed') fail({ message: mix.error });
    else if (mix.state === 'done') show(mix);
    else mount(result);
  };

  const show = mix => {
    const byId = new Map(mix.tracks.map(t => [t.id, t]));
    // One taken out since (hidden, or gone from the library) isn't played
    const songs = mix.order.map(id => byId.get(id)).filter(t => t?.playable && !t.hidden);
    const items = songs.map(t => ({ id: t.id, title: `${t.artist} · ${t.title}`, audio: true }));
    const play = startId => playItems(mix.name, items, startId);
    stopRows();
    const rows = trackRows({ tracks: songs.map((t, i) => ({ ...t, track: i + 1, artist: [t.artist, t.album].filter(Boolean).join(' · ') })) }, t => play(t.id));
    stopRows = rows.cleanup;
    const name = h('input', { value: mix.name, maxlength: 50, 'aria-label': 'The list\'s name' });
    const saved = h('span', { role: 'status' });
    mount(result,
      h('h2', {}, mix.name),
      h('div', { class: 'row' },
        h('button', { onclick: () => play() }, '▶ Play'),
        name,
        h('button', { class: 'secondary', onclick: async () => {
          try {
            const r = await api(`/api/lists/${encodeURIComponent(name.value.trim() || mix.name)}/tracks`, { method: 'POST', body: { ids: songs.map(t => t.id) } });
            mount(saved, h('a', { href: `#/list/${encodeURIComponent(r.tag)}/music` }, `Saved to ${r.tag} →`));
          } catch (e) { mount(saved, h('span', { class: 'error' }, e.message)); }
        } }, 'Save as a list'),
        saved),
      rows.element);
  };

  mount(view,
    h('h1', {}, '✨ AI playlist'),
    h('p', { class: 'muted' }, label ? [`Picked from ${label}. `, h('a', { href: '#/mix' }, 'Pick from all the music instead')] : 'Picked from all the music here, going by your ratings too.'),
    h('div', { class: 'card request-form' }, wish, h('div', { class: 'row' }, h('label', { class: 'row' }, 'Songs', count), make)),
    result);
  await follow();
  return () => { gone = true; clearTimeout(timer); stopRows(); };
}
