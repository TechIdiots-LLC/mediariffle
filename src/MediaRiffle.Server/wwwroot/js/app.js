import { api, refreshCsrf, download } from './api.js';
import { listFileBox, LIST_FILE_HELP } from './list-file.js';
import { h, mount, art, formatTime } from './dom.js';
import { Player, inTheater, exitTheater } from './player.js';
import { startQueue, positionOf, clearQueue } from './queue.js';
import { music, nowPlayingView, trackRows } from './music.js';
import { avatarEl, BUILT_IN, photoToJpeg } from './avatar.js';
import { adminGate, mfaSettings, askCheck } from './mfa.js';
import { requestsView } from './requests.js';
import { adminPluginsSection, pluginTiles } from './plugins.js';
import { adminAiSection } from './ai-settings.js';
import { mixView } from './mix.js';
import { gameTiles, gameView, systemView, adminGamesSection, continueTiles } from './games.js';

const view = document.getElementById('view');
const nav = document.getElementById('nav');
// The page's own buttons in the top bar, before Admin (a tab's Customize): each page fills it, and it's emptied on
// every page change
const pageActions = h('span', { class: 'page-actions' });
let state = { setupNeeded: false, user: null };
let player = null;
// Counts pages shown, so a page that took a while to load (a slow fetch) can tell another has been shown since
let routeSeq = 0;
let pageTimer = null;   // a page's auto-refresh, stopped when leaving it
let leaving = [];       // a page's clean-ups (e.g. no longer following the music player), run when leaving it
const onLeave = fn => leaving.push(fn);
const RESUME_KEY = 'mediariffle.resume';   // the video Continue watching was just clicked on

async function loadState() {
  state = await api('/api/auth/state');
  await refreshCsrf();   // the token belongs to the signed-in user, so it changes with sign-in
  renderNav();
  document.getElementById('foot').textContent = `MediaRiffle ${state.version ?? ''}`;
}

// ── Tabs ─────────────────────────────────────────────────────────────────────
// The media is split into top tabs, each with its own lists, favorites, categories and libraries. A tab shows only
// while an enabled library of its kind is there. "#/" opens the one last used on this device.

const TAB_NAMES = { shows: 'Shows', movies: 'Movies', music: 'Music', games: 'Games' };
const LIBRARY_TAB = { Shows: 'shows', Movies: 'movies', Music: 'music', Games: 'games' };
// The tab that was Videos, before Shows and Movies had one each: a link from then (a category, a list) shows both
const BOTH = 'videos';
const hasShows = tab => !tab || tab === 'shows' || tab === BOTH;
const hasMovies = tab => !tab || tab === 'movies' || tab === BOTH;
// The tabs a library is under: one for each of its kinds' tabs
const libraryTabs = l => [...new Set((l.kinds ?? [l.kind]).map(k => LIBRARY_TAB[k]))];
const TAB_KEY = 'mediariffle.tab';
let currentTab = null;   // the tab marked in the top bar

// The tab to open, or null when there are no libraries yet
function startTab() {
  const tabs = state.tabs ?? [];
  let saved = null;
  try { saved = localStorage.getItem(TAB_KEY); } catch { }
  if (saved === BOTH) saved = 'shows';
  return tabs.includes(saved) ? saved : tabs[0] ?? null;
}

// The tab a page belongs to: '' for one outside them all (Admin, Profile), null for one that could be either (a
// library, a category opened without a tab), which keeps the tab it was opened from
function tabOf(hash) {
  const m = hash.match(/^#\/(shows|movies|music|games|requests)$/) ?? hash.match(/^#\/(?:tag|list)\/[^/]+\/(shows|movies|music|games)$/);
  if (m) return m[1];
  if (/^#\/show\//.test(hash)) return 'shows';
  if (/^#\/movie\//.test(hash)) return 'movies';
  if (/^#\/(artist|album|listen)\/|^#\/now$|^#\/mix(\?|$)/.test(hash)) return 'music';
  if (/^#\/(game|system)\//.test(hash)) return 'games';
  if (/^#\/(admin|profile|link)$/.test(hash)) return '';
  return null;
}

function markTab(tab) {
  if (tab !== null && tab !== undefined) currentTab = tab || null;
  for (const a of nav.querySelectorAll('[data-tab]')) a.classList.toggle('active', a.dataset.tab === currentTab);
}

// What a Play all or Shuffle plays, kept to the tab's part of a category or list when it was opened from a tab
const inTab = (what, tab) => tab ? { ...what, tab } : what;

function renderNav() {
  if (!state.user) { mount(nav); return; }
  mount(nav,
    (state.tabs ?? []).map(t => h('a', { class: 'tab', href: `#/${t}`, 'data-tab': t }, TAB_NAMES[t] ?? t)),
    h('a', { class: 'tab', href: '#/requests', 'data-tab': 'requests' }, 'Requests'),
    h('span', { class: 'spacer' }),
    pageActions,
    state.user.isAdmin ? h('a', { href: '#/admin' }, 'Admin') : null,
    h('details', { class: 'usermenu' },
      h('summary', {}, avatarEl(state.user.avatar, 'sm', state.user.name), ' ', state.user.name),
      h('div', { class: 'menu' },
        h('a', { href: '#/profile' }, 'Profile'),
        h('a', { href: '#/switch' }, 'Switch user'),
        h('a', { href: '#/logout' }, 'Sign out'))));
  markTab();
}

function closeUserMenu() { nav.querySelector('.usermenu')?.removeAttribute('open'); }
// A click anywhere outside the open menu closes it
document.addEventListener('click', e => { if (!e.target.closest?.('.usermenu')) closeUserMenu(); });

function errorBox(e) { return h('p', { class: 'error' }, e?.message ?? String(e)); }

// ── Routes ───────────────────────────────────────────────────────────────────

const routes = [
  [/^#\/login$/, loginView],
  [/^#\/setup$/, setupView],
  [/^#\/join\/([\w-]+)$/, joinView],
  [/^#\/reset\/([^/]+)\/(.+)$/, m => resetView(decodeURIComponent(m[1]), m[2])],
  [/^#\/logout$/, logout],
  [/^#\/switch$/, switchView],
  [/^#\/add-account(?:\/(.+))?$/, m => signInForm(m[1] ? decodeURIComponent(m[1]) : '')],
  [/^#\/(shows|movies|music|games)$/, m => tabView(m[1])],
  // Videos, from before Shows and Movies had a tab each (a bookmark)
  [/^#\/videos$/, () => forward('#/shows')],
  [/^#\/library\/(\d+)(?:\/(shows|movies|music|games))?$/, m => libraryView(+m[1], m[2])],
  // A category or list opened from a tab ends in it ("…/music"): only that tab's part of it is shown and played
  [/^#\/tag\/([^/]+)(?:\/(shows|movies|videos|music|games))?$/, m => tagView(decodeURIComponent(m[1]), m[2])],
  [/^#\/list\/([^/]+)(?:\/(shows|movies|videos|music|games))?$/, m => listView(decodeURIComponent(m[1]), m[2])],
  [/^#\/game\/(\d+)$/, m => gameView(view, +m[1], { listsControl })],
  [/^#\/system\/(\w+)$/, m => systemView(view, m[1])],
  [/^#\/show\/(\d+)$/, m => showView(+m[1])],
  [/^#\/movie\/(\d+)$/, m => movieView(+m[1])],
  [/^#\/artist\/(\d+)$/, m => artistView(+m[1])],
  [/^#\/album\/(\d+)$/, m => albumView(+m[1])],
  [/^#\/play\/(\d+)$/, m => playView(+m[1])],
  [/^#\/listen\/(\d+)$/, m => listenView(+m[1])],
  [/^#\/now$/, nowView],
  // An AI playlist, picked from what the link names (?list=…, ?tag=…, ?library=…, ?artist=…) or from all the music
  [/^#\/mix(?:\?(.*))?$/, m => aiPlaylistView(new URLSearchParams(m[1] ?? ''))],
  [/^#\/requests$/, () => requestsView(view, { isAdmin: state.user.isAdmin })],
  [/^#\/admin$/, adminView],
  [/^#\/profile$/, profileView],
  [/^#\/link$/, linkView],
  [/^#?\/?$/, homeView],
];

// ── Back ─────────────────────────────────────────────────────────────────────
// A Back button in the top bar, as phones and the home-screen app have no browser back to tap. Each page the app opens
// is numbered in its history entry, so Back can tell going back within the app from leaving it: a page opened first
// (from a link, or a reload of the home-screen app) has none of ours before it, and Back goes home instead.
let pageNumber = 0;
const backButton = document.getElementById('back');
backButton.addEventListener('click', () => { if (pageNumber > 1) history.back(); else location.hash = '#/'; });

// A page sending us straight on to another (not signed in, a one-part movie, a song link): the new page takes this
// history entry and its number, so Back neither counts it as a page nor lands back on the one that sent us on
function forward(hash) {
  try { history.replaceState({ ...(history.state ?? {}), page: pageNumber }, '', hash); }
  catch { location.replace(hash); return; }
  route();   // replaceState doesn't fire hashchange
}

function numberPage(hash) {
  const n = history.state?.page;
  if (typeof n === 'number') pageNumber = n;   // back (or forward) to a page we numbered
  else {
    pageNumber += 1;
    try { history.replaceState({ ...(history.state ?? {}), page: pageNumber }, ''); } catch { }
  }
  // The player's page uses the screen's width (a large or 4K screen gets a large picture); the others keep theirs
  document.body.classList.toggle('play-page', /^#\/play\//.test(hash));
  backButton.hidden = /^#?\/?$/.test(hash) || /^#\/(shows|movies|music|games)$/.test(hash) || /^#\/(login|setup|join\/|reset\/)/.test(hash);
  markTab(tabOf(hash));
}

async function route() {
  closeUserMenu();
  numberPage(location.hash || '#/');
  routeSeq++;
  if (player) { player.destroy(); player = null; }
  if (pageTimer) { clearInterval(pageTimer); pageTimer = null; }
  for (const fn of leaving.splice(0)) fn();
  mount(pageActions);
  // Full screen carries on from one video to the next (see inTheater), and ends on any other page
  if (!/^#\/play\//.test(location.hash)) exitTheater();
  const hash = location.hash || '#/';
  const open = /^#\/(login|setup|join\/|reset\/|switch|add-account)/.test(hash);
  if (state.setupNeeded && !hash.startsWith('#/setup')) { forward('#/setup'); return; }
  if (!state.user && !open) { forward('#/login'); return; }
  for (const [re, fn] of routes) {
    const m = hash.match(re);
    if (m) {
      try { await fn(m); } catch (e) { mount(view, errorBox(e)); }
      toTop(hash);
      return;
    }
  }
  mount(view, h('p', {}, 'Page not found. ', h('a', { href: '#/' }, 'Home')));
  toTop(hash);
}

// A new page starts at the top: the page isn't reloaded, so the browser would keep where the last one was scrolled to
// (half way down a show, after scrolling a library). Not when the page sent us on (a redirect renders the next one).
function toTop(hash) {
  if ((location.hash || '#/') === hash) window.scrollTo(0, 0);
}

// ── Accounts ─────────────────────────────────────────────────────────────────

function credentialsForm({ title, intro, button, onSubmit, remember = false, extra = null, userName = '' }) {
  const user = h('input', { autocomplete: 'username', required: true, maxlength: 64, value: userName });
  const pass = h('input', { type: 'password', autocomplete: remember ? 'current-password' : 'new-password', required: true, minlength: remember ? 1 : 10 });
  const keep = h('input', { type: 'checkbox', checked: true });
  const msg = h('p', { class: 'error' });
  const form = h('form', { class: 'form card', onsubmit: async e => {
      e.preventDefault();
      msg.textContent = '';
      try { await onSubmit(user.value, pass.value, keep.checked); await loadState(); location.hash = '#/'; }
      catch (err) { msg.textContent = err.message; }
    } },
    h('h1', {}, title),
    intro ? h('p', { class: 'muted' }, intro) : null,
    extra,
    h('label', {}, 'User name', user),
    h('label', {}, 'Password', pass),
    remember ? h('label', { class: 'row', title: 'Also keeps this account under Switch user on this device' }, keep, 'Keep me signed in')
      : h('p', { class: 'muted' }, 'At least 10 characters.'),
    h('button', { type: 'submit' }, button),
    msg);
  mount(view, form);
  (userName ? pass : user).focus();
}

function loginView() {
  if (state.user) { forward('#/'); return; }
  // Accounts already signed in on this device: pick one instead of typing a password
  if (state.deviceAccounts > 0) { forward('#/switch'); return; }
  signInForm();
}

// The sign-in form: on the sign-in page, and from Switch user to add another account (`userName`: an account whose
// sign-in here ran out, typed in already)
function signInForm(userName = '') {
  // Google sign-in is a page navigation (to Google and back), not a fetch
  const google = state.google
    ? [h('a', { class: 'google-btn', href: '/api/auth/google/signin' }, 'Sign in with Google'), h('p', { class: 'muted or' }, 'or')]
    : null;
  credentialsForm({ title: state.user ? 'Add an account' : 'Sign in', button: 'Sign in', remember: true, userName,
    extra: [takeGoogleMessage(), google,
      state.deviceAccounts > 0 ? h('p', {}, h('a', { href: '#/switch' }, '← Accounts on this device')) : null],
    onSubmit: async (u, p, keep) => {
      await api('/api/auth/login', { method: 'POST', body: { userName: u, password: p, remember: keep } });
      music.close(true);   // the music and its queue were the other account's
    } });
}

// ── Switch user ──────────────────────────────────────────────────────────────

/**
 * The accounts signed in on this device, to switch to without a password (a PIN if its owner set one), or to take off
 * the device; adding another goes through the sign-in form. Open without being signed in, as the sign-in page.
 */
async function switchView() {
  const accounts = await api('/api/auth/accounts');
  if (!accounts.length) { forward(state.user ? '#/add-account' : '#/login'); return; }
  const msg = h('p', { class: 'error' });
  const done = async () => {
    music.close(true);   // the music and its queue were the other account's
    await loadState();
    location.hash = '#/';
  };
  const pick = async (a, card) => {
    msg.textContent = '';
    if (a.current) { location.hash = '#/'; return; }
    if (a.expired) { location.hash = `#/add-account/${encodeURIComponent(a.name)}`; return; }
    if (a.pin && !card.querySelector('input')) { askPin(a, card); return; }
    try { await api('/api/auth/accounts/switch', { method: 'POST', body: { userId: a.id } }); await done(); }
    catch (e) {
      if (e.data?.expired) location.hash = `#/add-account/${encodeURIComponent(a.name)}`;
      else msg.textContent = e.message;
    }
  };
  const askPin = (a, card) => {
    const pin = h('input', { type: 'password', inputmode: 'numeric', autocomplete: 'off', maxlength: 8, size: 8, placeholder: 'PIN', required: true });
    const err = h('span', { class: 'error' });
    card.append(h('form', { class: 'row account-pin', onsubmit: async e => {
      e.preventDefault();
      err.textContent = '';
      try { await api('/api/auth/accounts/switch', { method: 'POST', body: { userId: a.id, pin: pin.value } }); await done(); }
      catch (x) { err.textContent = x.message; pin.select(); }
    } }, pin, h('button', { type: 'submit' }, 'Switch'), err));
    pin.focus();
  };
  const forget = async (a, e) => {
    e.stopPropagation();
    if (!confirm(`Take ${a.name} off this device? Switching back will need the password.`)) return;
    await api('/api/auth/accounts/forget', { method: 'POST', body: { userId: a.id } });
    if (a.current) { music.close(true); await loadState(); }
    switchView();
  };
  mount(view,
    h('div', { class: 'accounts' },
      h('h1', {}, state.user ? 'Switch user' : 'Who\'s watching?'),
      h('div', { class: 'account-list' }, accounts.map(a => {
        const card = h('div', { class: 'card account' + (a.current ? ' current' : '') });
        card.append(
          h('button', { class: 'account-main', onclick: () => pick(a, card) },
            avatarEl(a.avatar, 'md', a.name),
            h('span', { class: 'account-name' }, a.name,
              h('span', { class: 'muted' }, [a.current ? ' · signed in' : null, a.admin ? ' · admin' : null, a.pin ? ' · 🔒 PIN' : null,
                a.expired ? ' · sign in again' : null].filter(Boolean).join(''))),
          ),
          h('button', { class: 'chip-x', title: 'Take off this device', onclick: e => forget(a, e) }, '×'));
        return card;
      })),
      msg,
      h('div', { class: 'row' },
        h('a', { class: 'google-btn', href: '#/add-account' }, '+ Add another account'),
        h('button', { class: 'secondary', onclick: async () => {
          if (!confirm('Sign out every account on this device?')) return;
          music.close(true);
          await api('/api/auth/logout?all=true', { method: 'POST' });
          await loadState();
          location.hash = '#/login';
        } }, 'Sign out of all')),
      h('p', { class: 'muted' }, 'Accounts signed in here with "Keep me signed in" are listed for 14 days after they\'re last used. ' +
        'An account can ask for a PIN before switching to it (its Profile).')));
}

async function profileView() {
  const account = await api('/api/auth/account');
  const message = takeGoogleMessage();
  let google;
  if (!state.google) google = h('p', { class: 'muted' }, 'Google sign-in isn\'t set up on this server.');
  else if (account.google) google = [
    h('p', {}, 'Linked to ', h('strong', {}, account.google), '. You can sign in with Google or with your password.'),
    h('div', { class: 'row' },
      h('a', { class: 'google-btn', href: '/api/auth/google/link' }, 'Link a different Google account'),
      h('button', { class: 'secondary', onclick: async () => {
        if (!confirm('Unlink your Google account? You\'ll sign in with your user name and password only.')) return;
        try { await api('/api/auth/google/unlink', { method: 'POST' }); profileView(); }
        catch (e) { alert(e.message); }
      } }, 'Unlink'))];
  else google = [
    h('p', { class: 'muted' }, 'Link your Google account to sign in with it instead of your password.'),
    h('a', { class: 'google-btn', href: '/api/auth/google/link' }, 'Link Google account')];
  const hidden = h('div');
  const devices = h('div');
  // Two-step verification: for admins (Admin asks for it); viewers have nothing it guards
  const mfa = state.user.isAdmin ? h('div') : null;
  mount(view,
    h('h1', {}, 'Profile'),
    h('div', { class: 'card' },
      pictureSection(account),
      h('p', {}, 'Signed in as ', h('strong', {}, account.name), state.user.isAdmin ? ' (admin)' : ''),
      mfa ? [h('h2', {}, 'Two-step verification'), mfa] : null,
      h('h2', {}, 'Password'),
      passwordSection(),
      h('h2', {}, 'Video quality'),
      qualitySection(account),
      h('h2', {}, 'Audio'),
      audioSection(account),
      h('h2', {}, 'Subtitles'),
      subtitleSection(account),
      h('h2', {}, 'Switch user PIN'),
      pinSection(account),
      h('h2', {}, 'Linked devices'),
      devices,
      h('h2', {}, 'Google'),
      message,
      google,
      h('h2', {}, 'Hidden'),
      hidden,
      h('h2', {}, 'My lists as a file'),
      h('p', { class: 'muted' }, 'Export your lists (Favorites too) as a spreadsheet file to keep or edit, and import one to add to them or update them. ' + LIST_FILE_HELP),
      listFileBox({ noun: 'list', exportPath: '/api/list-file', importPath: '/api/list-file' })));
  if (mfa) mfaSettings(mfa);
  devicesSection(devices);
  hiddenSection(hidden);
}

// Profile → Linked devices: TV and console apps signed in to this account with a code, to unlink
async function devicesSection(box) {
  let list;
  try { list = await api('/api/devices'); }
  catch (e) { mount(box, errorBox(e)); return; }
  mount(box,
    h('p', { class: 'muted' }, 'TV and console apps signed in to your account with a code. They browse and play, but can\'t ' +
      'change your account or open Admin. Changing your password unlinks them all.'),
    list.length
      ? h('table', {},
          h('tr', {}, h('th', {}, 'Device'), h('th', {}, 'Linked'), h('th', {}, 'Last used'), h('th', {})),
          list.map(d => h('tr', {},
            h('td', {}, d.name, d.lastAddress ? h('span', { class: 'muted' }, ` · ${d.lastAddress}`) : null),
            h('td', { class: 'muted' }, new Date(d.createdUtc).toLocaleDateString()),
            h('td', { class: 'muted' }, new Date(d.lastUsedUtc).toLocaleString()),
            h('td', {}, h('button', { class: 'secondary', onclick: async () => {
              if (!confirm(`Unlink ${d.name}? It will need a new code to sign in again.`)) return;
              try { await api(`/api/devices/${d.id}`, { method: 'DELETE' }); devicesSection(box); }
              catch (e) { alert(e.message); }
            } }, 'Unlink')))))
      : h('p', {}, 'None.'),
    h('p', {}, h('a', { href: '#/link' }, 'Link a device')));
}

// ── Link a device ────────────────────────────────────────────────────────────

/**
 * A TV or console app shows a code and this page's short address (/link): the user types the code, sees which device
 * it is and from where, and links it to their account. The device then signs itself in.
 */
function linkView() {
  const card = h('div', { class: 'form card' });
  const ask = () => {
    const code = h('input', { autocomplete: 'off', autocapitalize: 'characters', spellcheck: 'false', maxlength: 12, size: 12,
      placeholder: 'BCDF-2345', required: true, class: 'link-code' });
    const msg = h('p', { class: 'error' });
    mount(card, h('form', { onsubmit: async e => {
        e.preventDefault();
        msg.textContent = '';
        try { confirmLink(await api(`/api/devices/code/${encodeURIComponent(code.value.trim())}`)); }
        catch (err) { msg.textContent = err.message; }
      } },
      h('p', { class: 'muted' }, 'Enter the code your TV or console app shows to sign it in to your account.'),
      h('label', {}, 'Code', code),
      h('button', { type: 'submit' }, 'Next'),
      msg));
    code.focus();
  };
  const confirmLink = device => {
    const msg = h('p', { class: 'error' });
    mount(card,
      h('p', {}, 'Link ', h('strong', {}, device.name), device.address ? h('span', { class: 'muted' }, ` (${device.address})`) : null,
        ' to ', h('strong', {}, state.user.name), '? It will browse and play what you can, but can\'t change your account or open Admin.'),
      h('div', { class: 'row' },
        h('button', { onclick: async () => {
          msg.textContent = '';
          try {
            await api('/api/devices/link', { method: 'POST', body: { code: device.code } });
            mount(card, h('p', { class: 'ok' }, `${device.name} is linked and signs in by itself in a few seconds.`),
              h('p', {}, h('a', { href: '#/profile' }, 'Your linked devices')));
          } catch (err) { msg.textContent = err.message; }
        } }, 'Link'),
        h('button', { class: 'secondary', onclick: ask }, 'Not this one')),
      msg);
  };
  mount(view, h('h1', {}, 'Link a device'), card);
  ask();
}

// How Auto picks a video's quality: by the connection, best first, or below a ceiling to save data
const PREFERENCES = [
  ['auto', 'Auto', 'By the connection: the best it can keep up with, adjusting as it goes.'],
  ['high', 'High', 'The best first (the file as it is when this device plays it), stepping down only if the connection can\'t keep up.'],
  ['medium', 'Medium', 'Up to 720p: less data, still sharp on most screens.'],
  ['low', 'Low', 'Up to 480p: the least data, for slow or metered connections.'],
];

function preferenceSelect(value, onChange) {
  return h('select', { onchange: e => onChange(e.target.value) },
    PREFERENCES.map(([id, label]) => h('option', { value: id, selected: (value ?? 'auto') === id }, label)));
}

// Profile → Video quality: the user's own preference for Auto (an admin may have set it first), within any cap
function qualitySection(account) {
  const note = h('p', { class: 'muted' });
  const describe = id => {
    const cap = account.maxQuality ? ` An admin limits you to ${account.maxQualityLabel ?? account.maxQuality} at most.` : '';
    note.textContent = PREFERENCES.find(p => p[0] === id)[2] + cap +
      ' Picking a quality in the player overrides this for that video, on that device.';
  };
  describe(account.preferredQuality ?? 'auto');
  const msg = h('span', { class: 'error' });
  return h('div', {},
    h('label', { class: 'row' }, 'Auto plays ', preferenceSelect(account.preferredQuality, async value => {
      msg.textContent = '';
      try { await api('/api/auth/preferences', { method: 'PUT', body: { quality: value } }); account.preferredQuality = value; describe(value); }
      catch (e) { msg.textContent = e.message; }
    }), msg),
    note);
}

// Profile → Audio: the language a video starts in when it has a track in it and its default is another
function audioSection(account) {
  const msg = h('span', { class: 'error' });
  return h('div', {},
    h('label', { class: 'row' }, 'Start in ', h('select', { onchange: async e => {
      msg.textContent = '';
      try {
        const r = await api('/api/auth/audio-language', { method: 'PUT', body: { language: e.target.value } });
        account.audioLanguage = r.audioLanguage;
      } catch (err) { msg.textContent = err.message; }
    } },
      h('option', { value: '' }, 'each video\'s own language'),
      (account.subtitleLanguages ?? []).map(l => h('option', { value: l.id, selected: account.audioLanguage === l.id }, l.label))), msg),
    h('p', { class: 'muted' }, 'When a video\'s default audio is in another language and it has a track in this one (not a commentary ' +
      'or audio description), it starts with that track. Choosing audio in the player overrides this for that video.'));
}

// Profile → Subtitles: the language to turn on by itself when a video has a track in it
function subtitleSection(account) {
  const msg = h('span', { class: 'error' });
  return h('div', {},
    h('label', { class: 'row' }, 'Turn on ', h('select', { onchange: async e => {
      msg.textContent = '';
      try {
        const r = await api('/api/auth/subtitle-language', { method: 'PUT', body: { language: e.target.value } });
        account.subtitleLanguage = r.subtitleLanguage;
      } catch (err) { msg.textContent = err.message; }
    } },
      h('option', { value: '' }, 'no subtitles'),
      (account.subtitleLanguages ?? []).map(l => h('option', { value: l.id, selected: account.subtitleLanguage === l.id }, l.label + ' subtitles'))), msg),
    h('p', { class: 'muted' }, 'Used when a video has a subtitle track in that language (not a forced or commentary one). ' +
      'Picture subtitles that would have to be burned into the video are left off. Choosing subtitles in the player overrides this for that video.'));
}

// A PIN others on a shared device must enter to switch into this account; setting or removing it wants the password
function pinSection(account) {
  const box = h('div');
  const draw = () => {
    const pin = h('input', { type: 'password', inputmode: 'numeric', autocomplete: 'new-password', maxlength: 8, size: 8, placeholder: '4–8 digits' });
    const pass = h('input', { type: 'password', autocomplete: 'current-password', size: 16, placeholder: 'Your password', required: true });
    const msg = h('span', { class: 'error' });
    const save = async remove => {
      msg.textContent = '';
      try {
        const r = await api('/api/auth/pin', { method: 'POST', body: { password: pass.value, pin: remove ? null : pin.value } });
        account.pin = r.pin;
        draw();
      } catch (e) { msg.textContent = e.message; }
    };
    mount(box,
      h('p', { class: 'muted' }, account.pin
        ? '🔒 On: switching to this account from Switch user asks for the PIN.'
        : 'Off: anyone using a device you\'re signed in on can switch to this account from Switch user. A PIN stops that.'),
      h('form', { class: 'row', onsubmit: e => { e.preventDefault(); save(false); } },
        pin, pass, h('button', { type: 'submit' }, account.pin ? 'Change PIN' : 'Set PIN'),
        account.pin ? h('button', { type: 'button', class: 'secondary', onclick: () => save(true) }, 'Remove PIN') : null),
      msg);
  };
  draw();
  return box;
}

// What the user hid, to open or unhide in one place
async function hiddenSection(box) {
  let items;
  try { items = await api('/api/hidden'); }
  catch (e) { mount(box, errorBox(e)); return; }
  const link = i => ({ show: `#/show/${i.id}`, movie: `#/movie/${i.id}`, artist: `#/artist/${i.id}`, album: `#/album/${i.id}`,
    track: `#/listen/${i.id}` })[i.kind] ?? `#/play/${i.id}`;
  const label = { show: 'Show', movie: 'Movie', file: 'Episode', artist: 'Artist', album: 'Album', track: 'Song' };
  mount(box,
    h('p', { class: 'muted' }, 'Hidden shows, movies, episodes, artists, albums and songs stay listed, greyed out, but are left out of Play all, Shuffle and Continue watching.'),
    items.length
      ? h('table', {},
          h('tr', {}, h('th', {}, 'Type'), h('th', {}, 'Title'), h('th', {}, 'Hidden'), h('th', {})),
          items.map(i => h('tr', {},
            h('td', { class: 'muted' }, label[i.kind]),
            h('td', {}, h('a', { href: link(i) }, i.title), i.detail ? h('span', { class: 'muted' }, ` · ${i.detail}`) : null),
            h('td', { class: 'muted' }, new Date(i.createdUtc).toLocaleDateString()),
            h('td', {}, hideButton(i.kind, i.id, true, () => hiddenSection(box), label[i.kind].toLowerCase())))))
      : h('p', {}, 'Nothing hidden.'));
}

function setupView() {
  if (!state.setupNeeded) { forward('#/'); return; }
  credentialsForm({ title: 'Welcome to MediaRiffle', intro: 'Create the admin account. Others join with invite links you make under Admin.',
    button: 'Create admin account',
    onSubmit: (u, p) => api('/api/auth/setup', { method: 'POST', body: { userName: u, password: p } }) });
}

function joinView(m) {
  credentialsForm({ title: 'Join MediaRiffle', intro: 'Choose a user name and password for your account.', button: 'Create account',
    onSubmit: (u, p) => api('/api/auth/register', { method: 'POST', body: { invite: m[1], userName: u, password: p } }) });
}

// An admin's password reset link: a new password (twice), then signed in with it
function resetView(userId, token) {
  const pass = h('input', { type: 'password', autocomplete: 'new-password', required: true, minlength: 10 });
  const again = h('input', { type: 'password', autocomplete: 'new-password', required: true, minlength: 10 });
  const keep = h('input', { type: 'checkbox', checked: true });
  const msg = h('p', { class: 'error' });
  mount(view, h('form', { class: 'form card', onsubmit: async e => {
      e.preventDefault();
      msg.textContent = '';
      if (pass.value !== again.value) { msg.textContent = 'The two passwords aren\'t the same.'; return; }
      try {
        await api('/api/auth/reset-password', { method: 'POST', body: { userId, token, password: pass.value, remember: keep.checked } });
        music.close(true);   // anything playing was whoever was signed in here before
        await loadState();
        location.hash = '#/';
      } catch (err) { msg.textContent = err.message; }
    } },
    h('h1', {}, 'Choose a new password'),
    h('p', { class: 'muted' }, 'An admin sent you this link. It works once, for 24 hours.'),
    h('label', {}, 'New password', pass),
    h('label', {}, 'New password again', again),
    h('p', { class: 'muted' }, 'At least 10 characters.'),
    h('label', { class: 'row' }, keep, 'Keep me signed in'),
    h('button', { type: 'submit' }, 'Set password and sign in'),
    msg));
  pass.focus();
}

// Profile → picture: the current one, the built-in ones to pick from, or a photo (cropped and shrunk here first)
function pictureSection(account) {
  const box = h('div', { class: 'picture-section' });
  const msg = h('p', { class: 'error' });
  const done = async avatar => {
    account.avatar = avatar;
    // The menu's picture follows
    state.user.avatar = avatar;
    renderNav();
    draw();
  };
  const pick = async n => {
    msg.textContent = '';
    try { done(await api('/api/auth/avatar', { method: 'PUT', body: { emoji: n } })); } catch (e) { msg.textContent = e.message; }
  };
  const file = h('input', { type: 'file', accept: 'image/*', hidden: true, onchange: async () => {
    msg.textContent = '';
    const f = file.files[0];
    file.value = '';
    if (!f) return;
    try { done(await api('/api/auth/avatar/photo', { method: 'POST', body: await photoToJpeg(f) })); }
    catch (e) { msg.textContent = e.message || 'That picture couldn\'t be used.'; }
  } });
  const draw = () => mount(box,
    h('div', { class: 'row' },
      avatarEl(account.avatar, 'lg', account.name),
      h('div', { class: 'picture-actions' },
        h('button', { class: 'secondary', onclick: () => file.click() }, account.avatar?.photo ? 'Change photo' : 'Use a photo'),
        account.avatar?.photo ? h('button', { class: 'secondary', onclick: async () => {
          try { done(await api('/api/auth/avatar', { method: 'DELETE' })); } catch (e) { msg.textContent = e.message; }
        } }, 'Remove photo') : null),
      file),
    h('div', { class: 'avatar-grid', role: 'listbox', 'aria-label': 'Pictures' },
      BUILT_IN.map(([, what], n) => h('button', {
        class: 'avatar-choice' + (!account.avatar?.photo && account.avatar?.emoji === n ? ' chosen' : ''),
        title: what, 'aria-label': what, onclick: () => pick(n),
      }, avatarEl({ emoji: n }, 'md')))),
    msg);
  draw();
  return box;
}

// Profile → Password: the current one, then the new one twice. Other devices are signed out; this one stays.
function passwordSection() {
  const current = h('input', { type: 'password', autocomplete: 'current-password', required: true });
  const pass = h('input', { type: 'password', autocomplete: 'new-password', required: true, minlength: 10 });
  const again = h('input', { type: 'password', autocomplete: 'new-password', required: true, minlength: 10 });
  const msg = h('p', { class: 'error' });
  // With two-step verification set up, the server wants a check with it first: asked for here, then it carries on
  const check = h('div');
  const change = () => api('/api/auth/password', { method: 'POST', body: { current: current.value, new: pass.value } });
  const form = h('form', { class: 'password-form', onsubmit: async e => {
      e.preventDefault();
      msg.className = 'error';
      msg.textContent = '';
      if (pass.value !== again.value) { msg.textContent = 'The two new passwords aren\'t the same.'; return; }
      try {
        try { await change(); }
        catch (err) {
          if (err.data?.mfa !== 'verify') throw err;
          await askCheck(check);
          await change();
        }
        form.reset();
        msg.className = 'ok';
        msg.textContent = 'Password changed. Your other devices will need to sign in again.';
      } catch (err) { msg.textContent = err.message; }
    } },
    check,
    h('label', {}, 'Current password', current),
    h('label', {}, 'New password', pass),
    h('label', {}, 'New password again', again),
    h('div', { class: 'row' }, h('button', { type: 'submit' }, 'Change password'), h('span', { class: 'muted' }, 'At least 10 characters.')),
    msg);
  return form;
}

// Signs out the account in use (taking it off this device); others still signed in here are offered next
async function logout() {
  music.close(true);
  const r = await api('/api/auth/logout', { method: 'POST' });
  await loadState();
  location.hash = r?.others > 0 ? '#/switch' : '#/login';
}

// ── Browsing ─────────────────────────────────────────────────────────────────

// An episode opened by itself: it and the rest of its show after it, in order, as Play all (stopping after the last)
function playFrom(showId, showTitle, fileId) {
  startQueue({ show: showId }, '', showTitle, fileId).catch(() => { clearQueue(); location.hash = `#/play/${fileId}`; });
}

function playButtons(what, label, disabled = false) {
  const go = order => startQueue(what, order, label).catch(e => alert(e.message));
  return h('span', { class: 'row' },
    h('button', { onclick: () => go(''), disabled }, '▶ Play all'),
    h('button', { class: 'secondary', onclick: () => go('shuffle'), disabled }, '🔀 Shuffle'),
    h('button', { class: 'secondary', disabled, onclick: () => go('smart'),
      title: 'More of what you play through, less of what you skip, and what you haven\'t played lately or at all first' }, '🎯 Smart shuffle'),
    // Music only: the model picks songs
    state.ai && (what.tab === 'music' || what.artist) ? aiPlaylistLink(what, label) : null);
}

function aiPlaylistLink(what = {}, label = '') {
  const { tab, ...from } = what;
  const params = new URLSearchParams(label ? { ...from, label } : from);
  return h('a', { class: 'chip', href: `#/mix${params.size ? `?${params}` : ''}`, title: 'Say what you\'d like to hear, and AI picks from the music here' }, '✨ AI playlist');
}

async function aiPlaylistView(params) {
  const from = {};
  for (const k of ['tag', 'list']) if (params.get(k)) from[k] = params.get(k);
  for (const k of ['library', 'artist']) if (+params.get(k) > 0) from[k] = +params.get(k);
  if (!state.ai) { mount(view, h('p', {}, 'AI is off on this server.', state.user.isAdmin ? [' ', h('a', { href: '#/admin' }, 'Set it up under Admin → AI')] : '')); return; }
  let left = false, cleanup = null;
  onLeave(() => { left = true; cleanup?.(); });
  cleanup = await mixView(view, from, Object.keys(from).length ? params.get('label') || 'part of the music' : null);
  if (left) cleanup();
}

// An IMDb title search (the library has no IMDb ids), with the year when there is one
function imdbUrl(title, year) {
  return `https://www.imdb.com/find/?q=${encodeURIComponent(year ? `${title} ${year}` : title)}&s=tt`;
}

function imdbLink(title, year) {
  return h('a', { class: 'imdb-link', href: imdbUrl(title, year), target: '_blank', rel: 'noopener noreferrer',
    title: `Look up ${title} on IMDb` }, 'IMDb ↗');
}

// A tile's own IMDb button, over the picture's corner (a link can't sit inside the tile's link)
function imdbBadge(title, year) {
  return h('button', { class: 'tile-imdb', title: `Look up ${title} on IMDb`, 'aria-label': `Look up ${title} on IMDb`,
    onclick: e => { e.preventDefault(); e.stopPropagation(); window.open(imdbUrl(title, year), '_blank', 'noopener'); } }, 'IMDb');
}

// Hidden shows and movies stay listed, greyed out, so they can be opened and unhidden. The full name shows on hover.
function showTiles(shows) {
  return shows.map(i => h('a', { class: 'tile' + (i.hidden ? ' hidden' : ''), href: `#/show/${i.id}`, title: i.title },
    art(i.image), imdbBadge(i.title), h('div', { class: 'name' }, i.title),
    h('div', { class: 'sub' }, i.hidden ? 'Hidden' : `${i.episodes} episodes`)));
}

function movieTiles(movies) {
  return movies.map(i => h('a', { class: 'tile' + (i.hidden ? ' hidden' : ''), href: `#/movie/${i.id}`, title: i.year ? `${i.title} (${i.year})` : i.title },
    art(i.image), imdbBadge(i.title, i.year), h('div', { class: 'name' }, i.title),
    h('div', { class: 'sub' }, [i.hidden ? 'Hidden' : null, i.year, i.parts > 1 ? `${i.parts} parts` : null].filter(Boolean).join(' · '))));
}

// Hides a show, a movie or an episode from this user (it stays listed, greyed out), or shows it again
function hideButton(kind, id, hidden, onChange, noun) {
  return h('button', { class: 'secondary hide-btn', title: hidden ? `Show this ${noun} again` : `Leave this ${noun} out of Play all, Shuffle and Continue watching`,
    onclick: async e => {
      e.preventDefault(); e.stopPropagation();
      try { const r = await api(`/api/items/${kind}/${id}/hidden`, { method: 'PUT', body: { hidden: !hidden } }); onChange(r.hidden); }
      catch (err) { alert(err.message); }
    } }, hidden ? 'Unhide' : 'Hide');
}

const FAVORITES = 'Favorites';
const isFavorites = t => t.toLowerCase() === 'favorites' || t.toLowerCase() === 'favourites';

// A show's or movie's place in the user's own lists: a Favorite star, the lists it's in (× takes it out), and a box
// to add it to a list, existing or new. Only this user sees them.
function listsControl(kind, id, label = null) {
  const box = h('div', { class: 'row my-lists' });
  let tags = [], all = [];
  const msg = h('span', { class: 'error' });
  const save = async next => {
    msg.textContent = '';
    try { tags = await api(`/api/items/${kind}/${id}/lists`, { method: 'PUT', body: { tags: next } }); draw(); }
    catch (e) { msg.textContent = e.message; }
  };
  const input = h('input', { list: `my-lists-${kind}-${id}`, placeholder: 'Add to a list…', maxlength: 50, size: 18,
    onkeydown: e => { if (e.key === 'Enter') { e.preventDefault(); add(); } } });
  const add = () => {
    const t = input.value.trim();
    input.value = '';
    if (t && !tags.some(x => x.toLowerCase() === t.toLowerCase())) save([...tags, t]);
  };
  const draw = () => {
    const fav = tags.some(isFavorites);
    const others = tags.filter(t => !isFavorites(t));
    mount(box,
      label ? h('span', { class: 'muted' }, label) : null,
      h('button', { class: 'secondary fav' + (fav ? ' on' : ''), title: fav ? 'Take out of Favorites' : 'Add to Favorites',
        onclick: () => save(fav ? tags.filter(t => !isFavorites(t)) : [...tags, FAVORITES]) }, fav ? '★ Favorite' : '☆ Favorite'),
      others.map(t => h('span', { class: 'chip' },
        h('a', { href: `#/list/${encodeURIComponent(t)}` }, t),
        h('button', { class: 'chip-x', title: `Take out of ${t}`, onclick: () => save(tags.filter(x => x !== t)) }, '×'))),
      input,
      h('datalist', { id: `my-lists-${kind}-${id}` }, all.filter(t => !isFavorites(t) && !tags.includes(t)).map(t => h('option', { value: t }))),
      h('button', { class: 'secondary', onclick: add }, 'Add'),
      msg);
  };
  Promise.all([api(`/api/items/${kind}/${id}/lists`), api('/api/lists')])
    .then(([mine, lists]) => { tags = mine; all = lists.map(l => l.tag); draw(); })
    .catch(() => box.remove());
  return box;
}

function filterBox(onChange) {
  return h('input', { type: 'search', placeholder: 'Filter…', oninput: e => onChange(e.target.value.trim().toLowerCase()) });
}

// "#/" (the name in the top bar, the home-screen app's start): the tab last used here
// With no libraries yet there's no tab: a word on where they come from instead
function homeView() {
  const tab = startTab();
  if (tab) { forward(`#/${tab}`); return; }
  mount(view, h('div', { class: 'card empty-home' },
    h('h1', {}, 'Nothing here yet'),
    state.user.isAdmin
      ? h('p', {}, 'Add a library of shows, movies, music or games under ', h('a', { href: '#/admin' }, 'Admin'), ' to fill MediaRiffle.')
      : h('p', { class: 'muted' }, 'There are no libraries yet. When an admin adds some, they show here.')));
}

// A top tab: the user's lists, favorites and the categories with something of this tab's in them, its libraries,
// (Shows, Movies) Continue watching, Suggested and Recently added, (Games) Continue playing and the systems, each in the order the user set for this tab
async function tabView(tab) {
  // A tab whose libraries are gone or switched off (an old link, a bookmark): the start page instead
  if (!(state.tabs ?? []).includes(tab)) { forward('#/'); return; }
  try { localStorage.setItem(TAB_KEY, tab); } catch { }
  const music = tab === 'music', games = tab === 'games', shows = tab === 'shows', movies = tab === 'movies';
  const [allLibraries, recent, tags, lists, favorites, systems, added, plugins, suggested] = await Promise.all([api('/api/libraries'),
    shows || movies ? api(`/api/continue?tab=${tab}`) : games ? api('/api/games/continue') : [], api('/api/tags'), api('/api/lists'),
    api(`/api/lists/${FAVORITES}`), games ? api('/api/games/systems') : [], shows || movies ? api(`/api/added?tab=${tab}`) : {},
    games ? api('/api/plugins') : [], shows || movies ? api(`/api/suggested?tab=${tab}`) : []]);
  const gamePlugins = plugins.filter(p => p.kind === 'game');
  const libraries = allLibraries.filter(l => libraryTabs(l).includes(tab));
  const myLists = lists.filter(l => !isFavorites(l.tag) && l[tab] > 0);
  const myTags = tags.filter(t => t[tab] > 0 || t.libraryTabs?.includes(tab));
  const hasFavorites = music ? favorites.artists.length || favorites.albums.length || favorites.tracks.length
    : games ? favorites.games.length : shows ? favorites.shows.length : favorites.movies.length;
  // Each section: its heading, and what's under it (null when there's nothing to show; Customize still lists it)
  const sections = {
    lists: { title: 'My lists', body: myLists.length ? h('div', { class: 'chips' }, myLists.map(l =>
      h('a', { class: 'chip', href: `#/list/${encodeURIComponent(l.tag)}/${tab}` }, l.tag, h('span', { class: 'muted' }, ` ${l[tab]}`)))) : null },
    favorites: { title: '★ Favorites', body: hasFavorites ? h('div', { class: 'grid' }, music
        ? [artistTiles(favorites.artists), albumTiles(favorites.albums, true)]
        : games ? gameTiles(favorites.games) : shows ? showTiles(favorites.shows) : movieTiles(favorites.movies)) : null,
      link: hasFavorites && !games ? h('a', { href: `#/list/${FAVORITES}/${tab}` }, music && favorites.tracks.length
        ? `${favorites.tracks.length} song${favorites.tracks.length === 1 ? '' : 's'}, play or shuffle →` : 'Play or shuffle →') : null },
    categories: { title: 'Categories', body: myTags.length ? h('div', { class: 'chips' }, myTags.map(t =>
      h('a', { class: 'chip', href: `#/tag/${encodeURIComponent(t.tag)}/${tab}` }, t.tag, h('span', { class: 'muted' }, ` ${t[tab]}`)))) : null },
    systems: games ? { title: 'Systems', body: systems.length ? h('div', { class: 'chips' }, systems.map(s =>
      h('a', { class: 'chip' + (s.playable ? '' : ' off'), href: `#/system/${encodeURIComponent(s.id)}`, title: s.playable ? null : 'Not playable in a browser' },
        s.name, h('span', { class: 'muted' }, ` ${s.games}`)))) : null } : undefined,
    // Games that aren't in a library: plugins an admin added
    plugins: games ? { title: 'Browser games', body: gamePlugins.length ? h('div', { class: 'grid' }, pluginTiles(gamePlugins)) : null } : undefined,
    libraries: { title: 'Libraries', body: !libraries.length && gamePlugins.length ? null : libraries.length
      ? h('div', { class: 'grid' }, libraries.map(l =>
          h('a', { class: 'tile card', href: `#/library/${l.id}/${tab}` },
            h('div', { class: 'name' }, l.name), h('div', { class: 'sub' }, `${(l.kinds ?? [l.kind]).join(', ')} · ${l.files} files`),
            l.tags.length ? h('div', { class: 'sub' }, l.tags.join(', ')) : null)))
      : h('p', { class: 'muted' }, state.user.isAdmin ? 'No libraries yet: add them under Admin.' : 'No libraries yet.') },
    // One row that scrolls sideways, most recent first (the server sends the last 20)
    // Games: the last played, opening straight into the game
    continue: games ? { title: 'Continue playing', body: recent.length ? h('div', { class: 'strip' }, continueTiles(recent)) : null }
      : !shows && !movies ? undefined : { title: 'Continue watching', body: recent.length ? h('div', { class: 'strip' }, recent.map(r => {
      // ×: off this list (not hidden: the place is kept, and watching it again brings it back)
      const tile = h('a', { class: 'tile continue', href: `#/play/${r.file.id}`, title: r.show ? `${r.show} · ${r.file.title}` : r.file.title, onclick: ev => {
        sessionStorage.setItem(RESUME_KEY, String(r.file.id));
        if (r.showId) { ev.preventDefault(); playFrom(r.showId, r.show, r.file.id); } else clearQueue();
      } },
        art(r.file.image, r.file.duration ? r.file.position / r.file.duration : 0),
        h('button', { class: 'tile-x', title: 'Remove from Continue watching', 'aria-label': 'Remove from Continue watching',
          onclick: async e => {
            e.preventDefault(); e.stopPropagation();
            try { await api(`/api/continue/${r.file.id}`, { method: 'DELETE' }); tile.remove(); } catch (err) { alert(err.message); }
          } }, '×'),
        h('div', { class: 'name' }, r.show ?? r.file.title),
        h('div', { class: 'sub' }, r.show ? r.file.title : `${formatTime(r.file.position)} of ${formatTime(r.file.duration)}`));
      return tile;
    })) : null },
    // New, never watched, or not seen for long: the server's choice for today
    suggested: shows || movies ? { title: 'Suggested', body: suggested.length ? h('div', { class: 'strip' }, suggested.map(s =>
      h('a', { class: 'tile', href: `#/${movies ? 'movie' : 'show'}/${s.id}`, title: s.year ? `${s.title} (${s.year})` : s.title },
        art(s.image), imdbBadge(s.title, s.year), h('div', { class: 'name' }, s.title),
        h('div', { class: 'sub' }, s.why === 'new' ? 'New' : s.why === 'unwatched' ? 'Not watched yet'
          : `Last watched ${new Date(s.watched).toLocaleDateString(undefined, { month: 'short', year: 'numeric' })}`)))) : null } : undefined,
    // Newest first, one row that scrolls sideways: a show for each (with how many episodes came), or the movies
    added: shows ? { title: 'Recently added', body: added.shows?.length ? h('div', { class: 'strip' }, added.shows.map(s =>
        h('a', { class: 'tile', href: `#/show/${s.id}`, title: `${s.title} · added ${new Date(s.added).toLocaleDateString()}` },
          art(s.image), imdbBadge(s.title), h('div', { class: 'name' }, s.title),
          h('div', { class: 'sub' }, s.count > 1 ? `${s.count} new episodes` : s.episode.title)))) : null }
      : movies ? { title: 'Recently added', body: added.movies?.length ? h('div', { class: 'strip' }, movieTiles(added.movies)) : null }
      : undefined,
  };

  for (const id of Object.keys(sections)) if (!sections[id]) delete sections[id];

  // The user's own order for this tab, with "-" before a hidden section (kept on the account, so it follows them to
  // other devices)
  let layout = [...(state.user.homeLayout?.[tab] ?? Object.keys(sections))];
  let editing = false, dragging = null;
  const save = async () => {
    try { state.user.homeLayout = (await api('/api/auth/home-layout', { method: 'PUT', body: { tab, sections: layout } })).homeLayout; }
    catch (e) { alert(e.message); }
  };
  const change = async next => { layout = next; draw(); await save(); };
  const bare = entry => entry.replace(/^-/, '');
  const move = (id, to) => {
    const item = layout.find(x => bare(x) === id);
    const rest = layout.filter(x => bare(x) !== id);
    rest.splice(Math.max(0, Math.min(rest.length, to)), 0, item);
    return rest;
  };

  const sectionView = entry => {
    const hidden = entry.startsWith('-'), id = bare(entry), s = sections[id];
    if (!s) return null;
    if (!editing) return hidden || !s.body ? null : h('section', {}, h('div', { class: 'row' }, h('h2', {}, s.title), s.link), s.body);
    const at = layout.indexOf(entry);
    const head = h('div', { class: 'row home-head', draggable: 'true', title: 'Drag to move',
      ondragstart: e => { dragging = id; e.dataTransfer.effectAllowed = 'move'; e.dataTransfer.setData('text/plain', id); },
      ondragend: () => { dragging = null; } },
      h('span', { class: 'grip', 'aria-hidden': 'true' }, '⠿'),
      h('h2', {}, s.title),
      s.body ? null : h('span', { class: 'muted' }, 'nothing here yet'),
      h('span', { class: 'home-tools' },
        h('button', { class: 'secondary', title: 'Move up', 'aria-label': `Move ${s.title} up`, disabled: at === 0, onclick: () => change(move(id, at - 1)) }, '▲'),
        h('button', { class: 'secondary', title: 'Move down', 'aria-label': `Move ${s.title} down`, disabled: at === layout.length - 1, onclick: () => change(move(id, at + 1)) }, '▼'),
        h('label', { class: 'row' }, h('input', { type: 'checkbox', checked: !hidden,
          onchange: e => change(layout.map(x => x === entry ? (e.target.checked ? id : '-' + id) : x)) }), 'Show')));
    return h('section', { class: 'home-section' + (hidden ? ' off' : ''),
      ondragover: e => { if (dragging && dragging !== id) e.preventDefault(); },
      ondrop: e => { e.preventDefault(); if (dragging && dragging !== id) change(move(dragging, at)); } },
      head, hidden ? null : s.body);
  };

  // Customize is in the top bar, beside Admin
  const draw = () => {
    mount(pageActions, h('button', { class: 'link', onclick: () => { editing = !editing; draw(); } }, editing ? 'Done' : 'Customize'));
    mount(view,
      editing ? h('div', { class: 'row home-bar' },
        h('span', { class: 'muted' }, 'Drag a heading (or use ▲ ▼) to reorder; untick Show to hide a section.')) : null,
      music && state.ai && !editing ? h('p', {}, aiPlaylistLink()) : null,
      layout.map(sectionView));
  };
  draw();
}

// A library: what it holds, each kind under a heading of its own when it has several. Opened from a tab (#/library/<id>/
// <tab>), only the kinds of that tab, and Play all and Shuffle play only that part.
const LIBRARY_PARTS = {
  Shows: { path: 'shows', tiles: items => showTiles(items), title: 'Shows' },
  Movies: { path: 'movies', tiles: items => movieTiles(items), title: 'Movies' },
  Music: { path: 'artists', tiles: items => artistTiles(items), title: 'Music' },
  Games: { path: 'games', tiles: items => gameTiles(items), title: 'Games' },
};

async function libraryView(id, tab) {
  const lib = await api(`/api/libraries/${id}`);
  const all = lib.kinds ?? [lib.kind];
  const kinds = tab ? all.filter(k => LIBRARY_TAB[k] === tab) : all;
  if (!kinds.length) { forward(`#/library/${id}`); return; }
  tab = tab ?? LIBRARY_TAB[kinds[0]];
  markTab(tab);
  const parts = await Promise.all(kinds.map(async k => ({ k, items: await api(`/api/libraries/${id}/${LIBRARY_PARTS[k].path}`), grid: h('div', { class: 'grid' }) })));
  const name = i => i.title ?? i.name;
  const draw = q => parts.forEach(p => mount(p.grid, LIBRARY_PARTS[p.k].tiles(p.items.filter(i => !q || name(i).toLowerCase().includes(q)))));
  draw('');
  mount(view,
    // Games are played one at a time, so no Play all or Shuffle
    h('div', { class: 'row' }, h('h1', {}, lib.name), kinds.some(k => k !== 'Games') ? playButtons(inTab({ library: id }, tab), lib.name) : null, filterBox(draw)),
    lib.tags.length ? h('p', { class: 'muted' }, 'Categories: ', lib.tags.map((t, i) => [i ? ', ' : '', h('a', { href: `#/tag/${encodeURIComponent(t)}/${tab}` }, t)])) : null,
    parts.map(p => parts.length === 1 ? p.grid : p.items.length ? [h('h2', {}, LIBRARY_PARTS[p.k].title), p.grid] : null),
    parts.some(p => p.items.length) ? null : h('p', { class: 'muted' }, 'Nothing here yet. An admin can rescan under Admin.'));
}

// A category: every show, movie and artist in the libraries carrying this tag, to browse or play through. Opened from
// a tab, only that tab's part of it.
async function tagView(tag, tab) {
  const t = await api(`/api/tags/${encodeURIComponent(tag)}`);
  if (!hasShows(tab)) t.shows = [];
  if (!hasMovies(tab)) t.movies = [];
  if (tab && tab !== 'music') t.artists = t.albums = [];
  if (tab && tab !== 'games') t.games = [];
  const showGrid = h('div', { class: 'grid' }), movieGrid = h('div', { class: 'grid' }), artistGrid = h('div', { class: 'grid' }), albumGrid = h('div', { class: 'grid' });
  const gameGrid = h('div', { class: 'grid' });
  const draw = q => {
    const match = i => !q || (i.title ?? i.name).toLowerCase().includes(q);
    mount(showGrid, showTiles(t.shows.filter(match)));
    mount(movieGrid, movieTiles(t.movies.filter(match)));
    mount(artistGrid, artistTiles(t.artists.filter(match)));
    mount(albumGrid, albumTiles(t.albums.filter(match), true));
    mount(gameGrid, gameTiles(t.games.filter(match)));
  };
  draw('');
  const playable = t.shows.length || t.movies.length || t.artists.length || t.albums.length;
  mount(view,
    h('div', { class: 'row' }, h('h1', {}, t.tag), playable ? playButtons(inTab({ tag: t.tag }, tab), t.tag) : null, filterBox(draw),
      // The part an admin made from a list (the libraries' own tags are changed under Admin → Libraries)
      state.user.isAdmin && t.fromLists ? h('button', { class: 'secondary', onclick: async () => {
        if (!confirm(`Take what was added from lists out of the category "${t.tag}"? The lists themselves stay.`)) return;
        try { await api(`/api/admin/categories/${encodeURIComponent(t.tag)}`, { method: 'DELETE' }); location.hash = '#/'; }
        catch (e) { alert(e.message); }
      } }, 'Remove list part') : null,
      state.user.isAdmin && t.fromLists ? h('button', { class: 'secondary', title: 'Save the part made from lists as a spreadsheet file (Admin imports one)', onclick: () =>
        download(`/api/admin/categories/file?tag=${encodeURIComponent(t.tag)}`, 'mediariffle-category.csv').catch(e => alert(e.message)) }, 'Export') : null),
    t.shows.length ? [h('h2', {}, 'Shows'), showGrid] : null,
    t.movies.length ? [h('h2', {}, 'Movies'), movieGrid] : null,
    t.artists.length ? [h('h2', {}, 'Music'), artistGrid] : null,
    t.albums.length ? [h('h2', {}, 'Albums'), albumGrid] : null,
    t.games.length ? [h('h2', {}, 'Games'), gameGrid] : null);
}

// ── Music ────────────────────────────────────────────────────────────────────

// Hidden artists and albums stay listed, greyed out, like hidden shows
function artistTiles(artists) {
  return artists.map(a => h('a', { class: 'tile' + (a.hidden ? ' hidden' : ''), href: `#/artist/${a.id}`, title: a.name },
    art(a.image, 0, 'music'), h('div', { class: 'name' }, a.name),
    h('div', { class: 'sub' }, a.hidden ? 'Hidden' : `${a.albums} album${a.albums === 1 ? '' : 's'}`)));
}

function albumTiles(albums, showArtist = false) {
  return albums.map(a => h('a', { class: 'tile' + (a.hidden ? ' hidden' : ''), href: `#/album/${a.id}`, title: a.title },
    art(a.image, 0, 'music'), h('div', { class: 'name' }, a.title),
    h('div', { class: 'sub' }, [a.hidden ? 'Hidden' : null, showArtist ? a.artist : null, a.year,
      `${a.tracks} track${a.tracks === 1 ? '' : 's'}`].filter(Boolean).join(' · '))));
}

const hiddenNote = noun => h('p', { class: 'muted' }, `You've hidden this ${noun}: it's left out of Play all and Shuffle. Only you see this.`);

async function artistView(id) {
  const a = await api(`/api/artists/${id}`);
  const draw = () => mount(view,
    h('div', { class: 'row' }, h('h1', {}, a.name), playButtons({ artist: id }, a.name, a.hidden),
      hideButton('artist', id, a.hidden, x => { a.hidden = x; draw(); }, 'artist')),
    a.hidden ? hiddenNote('artist') : null,
    listsControl('artist', id),
    h('div', { class: 'grid' }, albumTiles(a.albums.map(x => ({ ...x, hidden: x.hidden || a.hidden })))),
    a.appearsOn.length ? [h('h2', {}, 'Appears on'), h('div', { class: 'grid' }, albumTiles(a.appearsOn, true))] : null);
  draw();
}

// A track's ☆: in or out of Favorites, from an album page
function trackFavorite(t) {
  const btn = h('button', { class: 'chip-x track-fav' + (t.favorite ? ' on' : ''), title: t.favorite ? 'Take out of Favorites' : 'Add to Favorites',
    onclick: async e => {
      e.preventDefault();
      try {
        const tags = await api(`/api/items/track/${t.id}/lists`);
        const saved = await api(`/api/items/track/${t.id}/lists`, { method: 'PUT',
          body: { tags: t.favorite ? tags.filter(x => !isFavorites(x)) : [...tags, FAVORITES] } });
        t.favorite = saved.some(isFavorites);
        btn.textContent = t.favorite ? '★' : '☆';
        btn.title = t.favorite ? 'Take out of Favorites' : 'Add to Favorites';
        btn.classList.toggle('on', t.favorite);
      } catch (err) { alert(err.message); }
    } }, t.favorite ? '★' : '☆');
  return btn;
}

async function albumView(id) {
  const a = await api(`/api/albums/${id}`);
  // A track starts the album from there, in the player bar
  const pick = t => startQueue({ album: id }, '', a.title, t.id).catch(e => alert(e.message));
  let stop = () => { };
  onLeave(() => stop());
  const draw = () => {
    stop();
    // A hidden album (or artist) greys out every track; otherwise each can be hidden on its own
    const off = a.hidden || a.artistHidden;
    const tracks = trackRows({ tracks: a.tracks.map(t => ({ ...t, off })) }, pick, t => off ? null : h('span', { class: 'row track-actions' },
      trackFavorite(a.tracks.find(x => x.id === t.id)),
      hideButton('track', t.id, t.hidden, x => { a.tracks.find(y => y.id === t.id).hidden = x; draw(); }, 'track')));
    stop = tracks.cleanup;
    mount(view,
      h('div', { class: 'album-head' },
        h('div', { class: 'listen-art' }, art(a.image, 0, 'music')),
        h('div', {},
          h('h1', {}, a.title),
          h('p', {}, h('a', { href: `#/artist/${a.artist.id}` }, a.artist.name), a.year ? ` · ${a.year}` : ''),
          h('p', { class: 'muted' }, `${a.tracks.length} track${a.tracks.length === 1 ? '' : 's'} · ${formatTime(a.duration)}`),
          h('div', { class: 'row' }, playButtons({ album: id }, a.title, off),
            a.artistHidden ? null : hideButton('album', id, a.hidden, x => { a.hidden = x; draw(); }, 'album')),
          a.artistHidden ? h('p', { class: 'muted' }, 'You\'ve hidden this artist. ', h('a', { href: `#/artist/${a.artist.id}` }, 'Unhide them on their page'))
            : a.hidden ? hiddenNote('album') : null,
          listsControl('album', id))),
      tracks.element);
  };
  draw();
}

// A link to a track (a list, Profile → Hidden): played in the player bar, shown on Now playing
async function listenView(fileId) {
  try { await music.playFile(fileId); }
  catch (e) { if (e.status === 404) { forward(`#/play/${fileId}`); return; } throw e; }
  forward('#/now');
}

// Now playing, with the playing track's Favorite and lists (a playlist is a list of tracks)
function nowView() { onLeave(nowPlayingView(view, t => listsControl('track', t.id, 'This track:'))); }

// One of the user's own lists (Favorites among them): the shows, movies, artists and albums they tagged with it, and
// its tracks, in the order they were added (a playlist). Opened from a tab, only that tab's part of it: the rest stays
// on the list, and Delete (Clear) takes off only this part.
async function listView(tag, tab) {
  const t = await api(`/api/lists/${encodeURIComponent(tag)}`);
  const counts = {
    shows: t.shows.length,
    movies: t.movies.length,
    music: t.artists.length + t.albums.length + t.tracks.length,
    games: t.games.length,
  };
  const mine = k => k === tab || (tab === BOTH && (k === 'shows' || k === 'movies'));
  const otherPart = tab ? Object.entries(counts).filter(([k]) => !mine(k)).reduce((n, [, c]) => n + c, 0) : 0;
  if (!hasShows(tab)) t.shows = [];
  if (!hasMovies(tab)) t.movies = [];
  if (tab && tab !== 'music') t.artists = t.albums = t.tracks = [];
  if (tab && tab !== 'games') t.games = [];
  const part = { shows: 'the shows', movies: 'the movies', music: 'the music', games: 'the games', videos: 'the shows and movies' }[tab];
  const suffix = tab ? `/${tab}` : '';
  const showGrid = h('div', { class: 'grid' }), movieGrid = h('div', { class: 'grid' });
  const artistGrid = h('div', { class: 'grid' }), albumGrid = h('div', { class: 'grid' }), gameGrid = h('div', { class: 'grid' });
  const draw = q => {
    const match = i => !q || (i.title ?? i.name).toLowerCase().includes(q);
    mount(showGrid, showTiles(t.shows.filter(match)));
    mount(movieGrid, movieTiles(t.movies.filter(match)));
    mount(artistGrid, artistTiles(t.artists.filter(match)));
    mount(albumGrid, albumTiles(t.albums.filter(match), true));
    mount(gameGrid, gameTiles(t.games.filter(match)));
  };
  draw('');
  // Its tracks: picking one plays the list from there; × takes it out of the list
  const remove = async track => {
    try {
      const tags = await api(`/api/items/track/${track.id}/lists`);
      await api(`/api/items/track/${track.id}/lists`, { method: 'PUT', body: { tags: tags.filter(x => x.toLowerCase() !== t.tag.toLowerCase()) } });
      listView(tag, tab);
    } catch (e) { alert(e.message); }
  };
  const tracks = trackRows({ tracks: t.tracks.map((x, i) => ({ ...x, track: i + 1, artist: [x.artist, x.album].filter(Boolean).join(' · ') })) },
    x => startQueue(inTab({ list: t.tag }, tab), '', t.tag, x.id).catch(e => alert(e.message)),
    x => h('button', { class: 'chip-x', title: `Take out of ${t.tag}`, onclick: () => remove(x) }, '×'));
  onLeave(tracks.cleanup);
  const playable = t.shows.length || t.movies.length || t.artists.length || t.albums.length || t.tracks.length;
  const empty = !playable && !t.games.length;
  mount(view,
    h('div', { class: 'row' }, h('h1', {}, t.favorites ? '★ Favorites' : t.tag), playable ? playButtons(inTab({ list: t.tag }, tab), t.tag) : null, empty ? null : filterBox(draw),
      // Rename (two lists by one name become one: the whole list, every tab's part) or delete the list; Favorites can
      // be cleared, not renamed
      t.favorites ? null : h('button', { class: 'secondary', onclick: async () => {
        const name = prompt('A new name for this list (an existing list\'s name puts the two together):', t.tag)?.trim();
        if (!name || name === t.tag) return;
        try { const r = await api(`/api/lists/${encodeURIComponent(t.tag)}`, { method: 'PUT', body: { name } }); location.replace(`#/list/${encodeURIComponent(r.tag)}${suffix}`); }
        catch (e) { alert(e.message); }
      } }, 'Rename'),
      // An admin's list can become a category everyone sees beside the libraries' own
      state.user.isAdmin && !t.favorites && !empty ? h('button', { class: 'secondary', title: 'Show everyone this list as a category', onclick: async () => {
        if (!confirm(`Make "${t.tag}" a category everyone can browse? It copies what is on the list now; your list stays yours.`)) return;
        try { const r = await api(`/api/admin/lists/${encodeURIComponent(t.tag)}/category`, { method: 'POST' }); location.hash = `#/tag/${encodeURIComponent(r.tag)}${suffix}`; }
        catch (e) { alert(e.message); }
      } }, 'Make category') : null,
      // The whole list (every tab's part) as a file; Profile imports one
      empty && !otherPart ? null : h('button', { class: 'secondary', title: 'Save this list as a spreadsheet file (Profile imports one)', onclick: () =>
        download(`/api/list-file?tag=${encodeURIComponent(t.tag)}`, 'mediariffle-list.csv').catch(e => alert(e.message)) }, 'Export'),
      empty && otherPart ? null : h('button', { class: 'secondary', onclick: async () => {
        const question = t.favorites
          ? (otherPart ? `Take ${part} out of Favorites? The rest stays in them.` : 'Take everything out of Favorites?')
          : otherPart ? `Take ${part} off the list "${t.tag}"? The rest stays on it, and nothing leaves the library.`
          : `Delete the list "${t.tag}"? What's on it stays in the library.`;
        if (!confirm(question)) return;
        try {
          await api(`/api/lists/${encodeURIComponent(t.tag)}${tab ? `?tab=${tab}` : ''}`, { method: 'DELETE' });
          location.hash = tab ? `#/${tab}` : '#/';
        } catch (e) { alert(e.message); }
      } }, t.favorites ? 'Clear favorites' : otherPart ? 'Clear this part' : 'Delete list')),
    h('p', { class: 'muted' }, 'Only you see your lists. Add a show, movie, artist, album or game to one from its page, and a song from Now playing.'),
    t.shows.length ? [h('h2', {}, 'Shows'), showGrid] : null,
    t.movies.length ? [h('h2', {}, 'Movies'), movieGrid] : null,
    t.artists.length ? [h('h2', {}, 'Artists'), artistGrid] : null,
    t.albums.length ? [h('h2', {}, 'Albums'), albumGrid] : null,
    t.tracks.length ? [h('h2', {}, 'Songs'), tracks.element] : null,
    t.games.length ? [h('h2', {}, 'Games'), gameGrid] : null,
    empty ? h('p', {}, 'Nothing in this list.') : null);
}

// An episode or movie part. A hidden one (on its own, or with its whole show or movie: `off`) is greyed out and
// can't be played from here; `onHide` adds the Hide/Unhide button for the episode itself.
// `play`: what opening it does instead of playing it alone (a show's episode plays on through the show)
function episodeRow(e, { off = false, onHide = null, play = null } = {}) {
  const done = e.finished;
  const disabled = off || e.hidden;
  const content = [
    art(e.image, e.duration && !done && !disabled ? e.position / e.duration : 0),
    h('div', {},
      h('div', { class: 'name' }, (e.episodeNumber ? `${e.episodeNumber}. ` : '') + e.title),
      h('div', { class: 'sub muted' }, disabled ? 'Hidden · ' : '', formatTime(e.duration) + (e.position > 30 && !done ? ` · stopped at ${formatTime(e.position)}` : ''),
        e.playable ? null : ' · can\'t be read')),
    h('span', { class: 'play' }, disabled ? '' : '▶')];
  return h('div', { class: 'episode' + (done ? ' watched' : '') + (disabled ? ' hidden' : '') },
    disabled ? h('div', { class: 'episode-main' }, content)
      : h('a', { class: 'episode-main', href: `#/play/${e.id}`,
        onclick: ev => { if (play) { ev.preventDefault(); play(e.id); } else clearQueue(); } }, content),
    onHide && !off ? hideButton('file', e.id, e.hidden, onHide, 'episode') : null);
}

async function showView(id) {
  const show = await api(`/api/shows/${id}`);
  const list = h('div', { class: 'episodes' });
  const tabs = h('div', { class: 'tabs' });
  // A show with other series (UK, All Stars, …: "UK - Season 01" folders) picks the series first, then its seasons
  const series = [...new Set(show.seasons.map(s => s.series))];
  const seriesTabs = series.length > 1 ? h('div', { class: 'tabs series-tabs' }) : null;
  const seasonLabel = s => series.length > 1 ? (s.number === 0 ? 'Specials' : `Season ${s.number}`) : s.title;
  let current = null;
  const pick = season => {
    current = season;
    if (seriesTabs) {
      for (const b of seriesTabs.children) b.classList.toggle('active', b.dataset.series === season.series);
      mount(tabs, show.seasons.filter(s => s.series === season.series).map(s => h('button', { 'data-id': s.id, onclick: () => pick(s) }, seasonLabel(s))));
    }
    for (const b of tabs.children) b.classList.toggle('active', b.dataset.id === String(season.id));
    mount(list, season.episodes.map(e => episodeRow(e, { off: show.hidden, onHide: hidden => { e.hidden = hidden; pick(current); },
      play: fileId => playFrom(id, show.title, fileId) })));
  };
  // A series opens on its first season with something unwatched
  const firstOf = name => {
    const seasons = show.seasons.filter(s => s.series === name);
    return seasons.find(s => s.episodes.some(e => !e.finished)) ?? seasons[0];
  };
  const draw = () => {
    if (seriesTabs) mount(seriesTabs, series.map(name => h('button', { 'data-series': name, onclick: () => pick(firstOf(name)) }, name || show.title)));
    else mount(tabs, show.seasons.map(s => h('button', { 'data-id': s.id, onclick: () => pick(s) }, s.title)));
    mount(view,
      h('div', { class: 'row' }, h('h1', {}, show.title), playButtons({ show: id }, show.title, show.hidden),
        hideButton('show', id, show.hidden, hidden => { show.hidden = hidden; draw(); }, 'show'), imdbLink(show.title)),
      show.hidden ? h('p', { class: 'muted' }, 'You\'ve hidden this show: it\'s left out of Play all, Shuffle and Continue watching. Only you see this.') : null,
      listsControl('show', id), seriesTabs, tabs, list);
    // Open on the season that was open, else the show's own first season with something unwatched
    const first = current ?? firstOf(series[0]) ?? show.seasons[0];
    if (first) pick(first);
  };
  draw();
}

async function movieView(id) {
  const movie = await api(`/api/movies/${id}`);
  if (movie.parts.length === 1 && !movie.hidden) { forward(`#/play/${movie.parts[0].id}`); return; }
  const draw = () => mount(view,
    h('div', { class: 'row' }, h('h1', {}, movie.title + (movie.year ? ` (${movie.year})` : '')),
      hideButton('movie', id, movie.hidden, hidden => { movie.hidden = hidden; draw(); }, 'movie'), imdbLink(movie.title, movie.year)),
    movie.hidden ? h('p', { class: 'muted' }, 'You\'ve hidden this movie: it\'s left out of Play all, Shuffle and Continue watching. Only you see this.') : null,
    listsControl('movie', id),
    h('div', { class: 'episodes' }, movie.parts.map(p => episodeRow({ ...p, title: movie.parts.length > 1 ? `Part ${p.partNumber}` : movie.title, episodeNumber: null }, { off: movie.hidden }))));
  draw();
}

async function playView(fileId) {
  const seq = routeSeq;
  const details = await api(`/api/files/${fileId}`);
  // Another page was shown meanwhile (Next clicked twice quickly): this one's player would play on, unseen and unstopped
  if (seq !== routeSeq) return;
  // Music (reached from a mixed queue, or an old link) plays on the listening page
  if (details.kind === 'Track') { forward(`#/listen/${fileId}`); return; }
  // A video takes over from the music
  music.close();
  const p = new Player(details);
  player = p;
  const place = positionOf(fileId);
  let queueBar = null;
  if (place) {
    p.setNavigation({ previous: place.previous?.id, next: place.next?.id });
    const nextLink = place.next ? h('a', { href: `#/play/${place.next.id}` }, `Next: ${place.next.title} →`) : null;
    queueBar = h('div', { class: 'row queue' },
      h('strong', {}, place.label), h('span', { class: 'muted' }, `${place.index + 1} of ${place.count}`), nextLink,
      h('button', { class: 'secondary', onclick: () => { clearQueue(); queueBar.remove(); } }, 'Stop after this'));
    // At the end, on to the next one after a moment (Cancel stays on this one)
    p.onFinished = () => {
      if (!place.next || !document.body.contains(queueBar)) return false;
      let left = 5;
      const msg = h('span', {}, `Next in ${left}…`);
      const cancel = h('button', { class: 'secondary', onclick: () => { clearInterval(timer); msg.textContent = 'Stopped.'; cancel.remove(); } }, 'Cancel');
      queueBar.append(msg, cancel);
      // In full screen the queue bar is out of sight: the countdown shows over the picture
      const flash = () => { if (inTheater()) p.flash(`Next in ${left}…`, place.next.title, 1500); };
      flash();
      const timer = setInterval(() => {
        if (--left > 0) { msg.textContent = `Next in ${left}…`; flash(); return; }
        clearInterval(timer);
        location.hash = `#/play/${place.next.id}`;
      }, 1000);
      return true;
    };
  }
  // Favorite or list the movie, or the show an episode is from, from here too
  const lists = details.movieId ? listsControl('movie', details.movieId)
    : details.showId ? listsControl('show', details.showId, 'This show:') : null;
  // Hide this movie, or this episode (a hidden show is unhidden from its own page); it keeps playing now
  const hideBox = h('div', { class: 'row' });
  const drawHide = () => mount(hideBox,
    details.movieId ? hideButton('movie', details.movieId, details.hidden.movie, x => { details.hidden.movie = x; drawHide(); }, 'movie')
      : details.hidden.show ? h('span', { class: 'muted' }, 'You\'ve hidden this show. ', h('a', { href: `#/show/${details.showId}` }, 'Unhide it on its page'))
      : hideButton('file', fileId, details.hidden.file, x => { details.hidden.file = x; drawHide(); }, 'episode'),
    (details.hidden.movie || details.hidden.file) ? h('span', { class: 'muted' }, 'Hidden: left out of Play all, Shuffle and Continue watching.') : null,
    // A one-part movie opens straight here, so its IMDb link is here too (an episode's is its show's)
    details.movieTitle ? imdbLink(details.movieTitle, details.movieYear) : details.showTitle ? imdbLink(details.showTitle) : null);
  drawHide();
  // Full screen's Hide: this episode (or movie) is hidden, and the next one plays, still full screen
  p.onHide = async () => {
    const kind = details.movieId ? 'movie' : 'file';
    try { await api(`/api/items/${kind}/${kind === 'movie' ? details.movieId : fileId}/hidden`, { method: 'PUT', body: { hidden: true } }); }
    catch (e) { p.flash('Couldn\'t hide it', e.message); return; }
    if (kind === 'movie') details.hidden.movie = true; else details.hidden.file = true;
    drawHide();
    if (p.nav.next) p.goNext();
    else { p.flash('Hidden', 'Nothing after this one'); p.video.pause(); }
  };
  mount(view, h('h1', {}, details.summary.title), queueBar, p.element(), lists, hideBox,
    h('p', { class: 'muted' }, [details.videoCodec, details.width ? `${details.width}×${details.height}` : null, details.container].filter(Boolean).join(' · ')));
  // Arriving in full screen, or from a queue (the next one): what this is, for a few seconds, so it's easy to skip on
  if (inTheater() || place) p.flash(details.summary.title, place ? `${place.label} · ${place.index + 1} of ${place.count}` : null);
  // Only Continue watching picks up where you stopped; anything else starts at the beginning and offers the old place
  const resumeAsked = sessionStorage.getItem(RESUME_KEY) === String(fileId);
  sessionStorage.removeItem(RESUME_KEY);
  const saved = details.summary.position;
  try {
    await p.start(resumeAsked ? null : 0);
    if (!resumeAsked && saved > 30 && !details.summary.finished && details.summary.duration - saved > 60) p.offerResume(saved);
  }
  catch (e) { p.status.textContent = e.message; }
}

// ── Admin ────────────────────────────────────────────────────────────────────

// "every 30 minutes", "every 6 hours", "every day"
const everyText = minutes => minutes % 1440 === 0 ? (minutes === 1440 ? 'every day' : `every ${minutes / 1440} days`)
  : minutes % 60 === 0 ? (minutes === 60 ? 'every hour' : `every ${minutes / 60} hours`) : `every ${minutes} minutes`;

// Add or edit a library, in place of the "Add a library" button. defaultMinutes: the server's rescan interval
function libraryForm(lib, defaultMinutes) {
  const name = h('input', { value: lib?.name ?? '', maxlength: 100, required: true });
  // What the folder holds: any of them; a scan files each file under the one it is
  const had = lib?.kinds ?? ['Shows'];
  const kindBoxes = ['Shows', 'Movies', 'Music', 'Games'].map(k => ({ k, box: h('input', { type: 'checkbox', value: k, checked: had.includes(k) }) }));
  const kinds = () => kindBoxes.filter(x => x.box.checked).map(x => x.k);
  const path = h('input', { value: lib?.path ?? '', size: 50, placeholder: '/mnt/media/Shows or \\\\files.example.lan\\Media\\Shows', required: true });
  const tags = h('input', { value: lib?.tags ?? '', size: 40, placeholder: 'e.g. Cartoons, Kids' });
  const enabled = h('input', { type: 'checkbox', checked: lib?.enabled ?? true });
  // How often it's rescanned for new and changed files: the server's setting, or its own
  const own = lib?.scanIntervalMinutes ?? null;
  const choices = [5, 10, 15, 30, 60, 120, 360, 720, 1440, 10080];
  if (own > 0 && !choices.includes(own)) choices.push(own);
  const interval = h('select', {},
    h('option', { value: '' }, `Server default (${defaultMinutes > 0 ? everyText(defaultMinutes) : 'only when asked'})`),
    choices.sort((a, b) => a - b).map(m => h('option', { value: m, selected: own === m }, everyText(m)[0].toUpperCase() + everyText(m).slice(1))),
    h('option', { value: 0, selected: own === 0 }, 'Only when asked (and when the server starts)'));
  const msg = h('p', { class: 'muted' });
  const check = async () => {
    msg.className = 'muted'; msg.textContent = 'Checking…';
    if (!kinds().length) { msg.className = 'error'; msg.textContent = 'Tick what the folder holds first.'; return; }
    const r = await api('/api/admin/libraries/check', { method: 'POST', body: { path: path.value, kinds: kinds() } });
    msg.className = r.ok ? 'ok' : 'error';
    mount(msg, r.message, r.sample?.length ? h('br') : null, (r.sample ?? []).map(s => [h('br'), h('code', {}, s)]));
  };
  const save = async e => {
    e.preventDefault();
    try {
      const body = { name: name.value, kinds: kinds(), path: path.value, tags: tags.value, enabled: enabled.checked,
        scanIntervalMinutes: interval.value === '' ? null : +interval.value };
      if (lib) await api(`/api/admin/libraries/${lib.id}`, { method: 'PUT', body });
      else await api('/api/admin/libraries', { method: 'POST', body });
      await loadState();   // a library of a new kind brings its tab, the last of a kind takes it away
      adminView();
    } catch (err) { msg.className = 'error'; msg.textContent = err.message; }
  };
  mount(document.getElementById('library-form'), h('form', { class: 'card form-wide', onsubmit: save },
    h('h2', {}, lib ? `Edit ${lib.name}` : 'Add a library'),
    h('label', {}, 'Name', name),
    h('fieldset', { class: 'kinds' }, h('legend', {}, 'Holds'),
      kindBoxes.map(x => h('label', { class: 'row' }, x.box, x.k)),
      h('p', { class: 'muted' }, 'Tick all it has: each file is filed once. With both Shows and Movies, a video named like an episode (S01E02, 1x02) or in a season folder is an episode, the rest are movies.')),
    h('label', {}, 'Folder', h('span', { class: 'row' }, path, h('button', { type: 'button', class: 'secondary', onclick: check }, 'Check folder'))),
    h('label', {}, 'Tags', tags),
    h('label', {}, 'Look for new files', interval),
    h('label', { class: 'row' }, enabled, 'Enabled'),
    lib && lib.path ? h('p', { class: 'muted' }, 'Changing the folder rescans it from scratch. Changing what it holds files it again, keeping everyone\'s place.') : null,
    msg,
    h('div', { class: 'row' }, h('button', { type: 'submit' }, lib ? 'Save' : 'Add and scan'),
      h('button', { type: 'button', class: 'secondary', onclick: () => adminView() }, 'Cancel'))));
  name.focus();
}

// Release notes (Markdown from CHANGELOG.md), as far as they use it: headings, bullets, **bold**, `code` and links
function releaseNotes(text) {
  const inline = s => s.split(/(\*\*[^*]+\*\*|`[^`]+`|\[[^\]]+\]\(https?:\/\/[^)\s]+\))/).map(p => {
    const link = p.match(/^\[([^\]]+)\]\((https?:\/\/[^)\s]+)\)$/);
    return link ? h('a', { href: link[2], target: '_blank', rel: 'noopener' }, link[1])
      : p.startsWith('**') && p.endsWith('**') && p.length > 4 ? h('strong', {}, p.slice(2, -2))
      : p.startsWith('`') && p.endsWith('`') && p.length > 2 ? h('code', {}, p.slice(1, -1)) : p;
  });
  const out = [];
  let list = null;
  for (const line of text.replace(/\r/g, '').split('\n')) {
    if (/^\s*-\s+/.test(line)) {
      if (!list) { list = h('ul'); out.push(list); }
      list.append(h('li', {}, inline(line.replace(/^\s*-\s+/, ''))));
    }
    else if (/^\s{2,}\S/.test(line) && list) list.lastChild.append(' ', ...inline(line.trim()));   // a bullet's next line
    else if (/^#+\s/.test(line)) { list = null; out.push(h('h4', {}, inline(line.replace(/^#+\s+/, '')))); }
    else if (line.trim()) { list = null; out.push(h('p', {}, inline(line.trim()))); }
  }
  return out;
}

// Admin → Updates: this version, newer releases and their notes, and updating to the newest (UpdateService)
function updatesSection(playing) {
  const box = h('div', { class: 'card updates' }, h('span', { class: 'muted' }, 'Looking for updates…'));
  const active = s => ['downloading', 'installing', 'checking', 'rolling_back'].includes(s?.state);
  let asked = null, timer = null;
  const poll = on => {
    clearInterval(timer);
    timer = on ? setInterval(async () => {
      if (!box.isConnected) { clearInterval(timer); return; }
      try { show(await api('/api/admin/updates')); } catch { /* restarting: the next tick tries again */ }
    }, 3000) : null;
  };
  const show = u => {
    const s = u.status && (!asked || u.status.version === asked) ? u.status : null;
    const newest = u.releases[0];
    const working = u.pending || active(s);
    // The new version answers: its page has new scripts
    if (asked && s?.state === 'done' && u.current === asked) { location.reload(); return; }
    const progress = u.pending ? h('p', {}, '⏳ Waiting for the updater to start…')
      : s ? h('p', { class: s.state === 'failed' || s.state === 'rolled_back' ? 'error' : s.state === 'done' ? '' : 'muted' },
          { done: '✓ ', failed: '✗ ', rolled_back: '↩ ' }[s.state] ?? '⏳ ', s.message,
          s.state === 'failed' || s.state === 'rolled_back' ? h('span', { class: 'muted' }, ` (log: ${s.log})`) : null)
      : null;
    mount(box,
      h('div', { class: 'row' },
        h('span', {}, `MediaRiffle ${u.current}`, newest ? ` · ${newest.version} is available` : ' · up to date'),
        h('span', { class: 'muted' }, u.checkedUtc ? `checked ${new Date(u.checkedUtc).toLocaleString()}` : ''),
        h('button', { class: 'secondary', disabled: working, onclick: async e => {
          e.target.disabled = true; e.target.textContent = 'Checking…';
          try { show(await api('/api/admin/updates/check', { method: 'POST' })); } catch (err) { alert(err.message); show(u); }
        } }, 'Check now'),
        h('a', { href: u.page, target: '_blank', rel: 'noopener' }, `Releases on ${u.source}`)),
      u.error ? h('p', { class: 'error' }, u.error) : null,
      progress,
      newest && !working ? (u.whyNot ? h('p', { class: 'muted' }, u.whyNot)
        : !newest.ready ? h('p', { class: 'muted' }, `${newest.version} has no ${newest.file ?? 'file for this system'} with checksums to update from; download it from the releases page.`)
        : h('div', { class: 'row' }, h('button', { onclick: async () => {
            if (!confirm(`Update to MediaRiffle ${newest.version}? The server restarts, so ${playing ? `the ${playing} stream(s) playing now stop` : 'anyone who starts watching meanwhile is interrupted'} for a minute or so. If the new version doesn't start, the old one is put back.`)) return;
            try {
              await api('/api/admin/updates/install', { method: 'POST', body: { version: newest.version } });
              asked = newest.version;
              show(await api('/api/admin/updates'));
            } catch (err) { alert(err.message); }
          } }, `Update to ${newest.version}`),
          h('span', { class: 'muted' }, 'Settings, accounts and watch positions are kept.'))) : null,
      u.releases.map((r, i) => h('details', { open: i === 0 && u.releases.length === 1 },
        h('summary', {}, `${r.name}${r.publishedUtc ? ' · ' + new Date(r.publishedUtc).toLocaleDateString() : ''}${r.prerelease ? ' (pre-release)' : ''}`),
        h('div', { class: 'notes' }, releaseNotes(r.notes)),
        h('a', { href: r.url, target: '_blank', rel: 'noopener' }, 'Release page'))));
    poll(working || !!asked && !s);
  };
  api('/api/admin/updates').then(show, e => mount(box, h('span', { class: 'error' }, e.message)));
  return box;
}

async function adminView() {
  if (!state.user?.isAdmin) { forward('#/'); return; }
  let users, invites, scan, sessions, qualities, libraries;
  try {
    [users, invites, scan, sessions, qualities, libraries] = await Promise.all([
      api('/api/admin/users'), api('/api/admin/invites'), api('/api/admin/scan'), api('/api/admin/sessions'), api('/api/admin/qualities'),
      api('/api/admin/libraries')]);
  } catch (e) {
    // Admin wants two-step verification first: a check, or setting one up (guided)
    if (e.data?.mfa) { await adminGate(view, () => { if (location.hash === '#/admin') adminView(); }); return; }
    throw e;
  }

  const link = h('input', { readonly: true, size: 60 });
  const asAdmin = h('input', { type: 'checkbox' });
  // A password reset link just made, to copy and send (it isn't stored, so it shows only here, once)
  const resetBox = h('div');
  const showResetLink = (name, url) => {
    const input = h('input', { readonly: true, size: 60, value: url });
    mount(resetBox, h('div', { class: 'card reset-link' },
      h('p', {}, `Send ${name} this link to choose a new password. It works once, for 24 hours.`),
      h('div', { class: 'row' }, input,
        h('button', { class: 'secondary', onclick: async e => {
          try { await navigator.clipboard.writeText(url); e.target.textContent = 'Copied ✓'; } catch { input.select(); }
        } }, 'Copy'),
        h('button', { class: 'chip-x', title: 'Close', onclick: () => mount(resetBox) }, '×'))));
    input.select();
  };
  const days = h('input', { type: 'number', min: 1, max: 30, value: 7, size: 3 });
  const makeInvite = async () => {
    const r = await api('/api/admin/invites', { method: 'POST', body: { isAdmin: asAdmin.checked, days: +days.value } });
    link.value = r.link;
    link.select();
  };

  const scanText = s => s.isScanning ? `Scanning: ${s.progress ?? '…'}`
    : `${s.lastResult}${s.lastScanUtc ? ' (' + new Date(s.lastScanUtc).toLocaleString() + ')' : ''}`;
  const scanMsg = h('span', { class: 'muted' }, scanText(scan));

  // File counts and scan status, refreshed every 3 s while this page is open (in place, so an open form isn't lost)
  const cells = new Map();
  const statusText = l => !l.enabled ? 'Disabled'
    : (l.status ? `${{ ok: '✓', warning: '⚠', scanning: '…', unavailable: '✗', error: '✗' }[l.status.state] ?? ''} ${l.status.message}`
      : 'Waiting for the first scan') + nextText(l);
  // When its interval rescans it next: a time today, else a day and time
  const nextText = l => {
    if (!l.nextScanUtc || ['scanning', 'queued'].includes(l.status?.state)) return '';
    const at = new Date(l.nextScanUtc);
    const today = at.toDateString() === new Date().toDateString();
    return ` · next ${today ? at.toLocaleTimeString([], { hour: 'numeric', minute: '2-digit' })
      : at.toLocaleString([], { weekday: 'short', hour: 'numeric', minute: '2-digit' })}`;
  };
  const fillRow = l => {
    const c = cells.get(l.id);
    if (!c) return;
    c.files.textContent = l.unreadable ? `${l.files} (${l.unreadable} unreadable)` : String(l.files);
    c.status.textContent = statusText(l);
    c.status.className = l.status?.state === 'unavailable' || l.status?.state === 'error' ? 'error' : l.status?.state === 'warning' ? '' : 'muted';
  };
  pageTimer = setInterval(async () => {
    try {
      const [s, libs] = await Promise.all([api('/api/admin/scan'), api('/api/admin/libraries')]);
      scanMsg.textContent = scanText(s);
      libs.forEach(fillRow);
    } catch { /* signed out or offline: the next tick tries again */ }
  }, 3000);

  mount(view,
    h('h1', {}, 'Admin'),
    h('h2', {}, 'Updates'),
    updatesSection(sessions.length),
    h('h2', {}, 'Libraries'),
    h('p', { class: 'muted' }, 'Folders of shows, movies, music or games, on this server or a file share. Tags (comma-separated, as in Media Library Manager) are the categories everyone can browse and shuffle.'),
    libraries.length ? h('table', {},
      h('tr', {}, h('th', {}, 'Name'), h('th', {}, 'Holds'), h('th', {}, 'Folder'), h('th', {}, 'Tags'), h('th', {}, 'Files'), h('th', {}, 'Status'), h('th', {})),
      libraries.map(l => {
        const files = h('td', {}), status = h('td', {});
        cells.set(l.id, { files, status });
        fillRow(l);
        return [l, files, status];
      }).map(([l, files, status]) => h('tr', { class: l.enabled ? '' : 'muted' },
        h('td', {}, l.name, l.enabled ? null : ' (disabled)'), h('td', {}, l.kinds.join(', ')), h('td', {}, h('code', {}, l.path)),
        h('td', {}, l.tags ?? ''), files, status,
        h('td', { class: 'row' },
          h('button', { class: 'secondary', onclick: () => libraryForm(l, scan.defaultIntervalMinutes) }, 'Edit'),
          // This library only: its row says when it's waiting, scanning and done
          h('button', { class: 'secondary', disabled: !l.enabled, title: l.enabled ? `Scan ${l.name} now` : 'Switched off', onclick: async () => {
            try {
              await api(`/api/admin/libraries/${l.id}/scan`, { method: 'POST' });
              const c = cells.get(l.id);
              if (c) { c.status.textContent = 'Waiting to scan…'; c.status.className = 'muted'; }
            } catch (e) { alert(e.message); }
          } }, 'Scan'),
          h('button', { class: 'danger', onclick: async () => {
            if (!confirm(`Remove ${l.name}? Its files stay where they are; only MediaRiffle's list of them (and everyone's place in them) goes.`)) return;
            await api(`/api/admin/libraries/${l.id}`, { method: 'DELETE' }); await loadState(); adminView();
          } }, 'Remove')))))
      : h('p', {}, 'No libraries yet.'),
    h('div', { class: 'row' }, h('button', { class: 'secondary', onclick: async () => { await api('/api/admin/scan', { method: 'POST' }); scanMsg.textContent = 'Scan requested…'; } }, 'Scan now'), scanMsg),
    h('div', { id: 'library-form' }, h('button', { onclick: () => libraryForm(null, scan.defaultIntervalMinutes) }, 'Add a library')),
    libraries.some(l => l.kinds.includes('Games')) ? [h('h2', {}, 'Games'), adminGamesSection()] : null,
    h('h2', {}, 'Plugins'),
    adminPluginsSection(loadState),
    h('h2', {}, 'AI'),
    adminAiSection(loadState),
    h('h2', {}, 'Categories'),
    h('p', { class: 'muted' }, 'The categories made from lists (Make category on a list\'s page), as a spreadsheet file: export them to keep or edit, ' +
      'and import one to add to them or update them; a file of someone\'s lists (Lists, under Users) works too. A library\'s own tags aren\'t in it: ' +
      'they\'re set on the library. ' + LIST_FILE_HELP),
    listFileBox({ noun: 'category', nouns: 'categories', exportPath: '/api/admin/categories/file', importPath: '/api/admin/categories/file' }),
    h('h2', {}, 'Invite someone'),
    h('div', { class: 'card' },
      h('div', { class: 'row' }, h('label', { class: 'row' }, asAdmin, 'Admin'), h('label', { class: 'row' }, 'Valid for', days, 'days'),
        h('button', { onclick: makeInvite }, 'Make invite link')),
      h('p', {}, link),
      h('p', { class: 'muted' }, 'The link works once. Only this page shows it; it isn\'t stored.')),
    h('h2', {}, 'Users'),
    resetBox,
    h('table', {}, h('tr', {}, h('th', {}, 'Name'), h('th', {}, 'Role'), h('th', { title: 'The best quality this user may stream' }, 'Best quality'),
        h('th', { title: 'How Auto picks for this user; they can change it under Profile' }, 'Default quality'), h('th', {}, 'Joined'), h('th', {})),
      users.map(u => h('tr', {},
        h('td', { class: 'user-cell' }, avatarEl(u.avatar, 'sm', u.userName), ' ', u.userName, u.lockedOut ? h('span', { class: 'error' }, ' (locked out)') : null,
          u.mfa ? h('span', { class: 'muted', title: 'Has a passkey or an authenticator app' }, ' 🔑') : null),
        // Your own role is fixed here (another admin can change it), so Admin can't be left without anyone
        h('td', {}, u.userName === state.user.name ? (u.isAdmin ? 'Admin' : 'Viewer') : h('select', { onchange: async e => {
            const admin = e.target.value === 'admin';
            if (admin && !confirm(`Make ${u.userName} an admin? Admins can add and remove libraries, users and invites.`)) { e.target.value = 'viewer'; return; }
            try { await api(`/api/admin/users/${u.id}/role`, { method: 'POST', body: { isAdmin: admin } }); }
            catch (err) { alert(err.message); }
            adminView();
          } },
          h('option', { value: 'viewer', selected: !u.isAdmin }, 'Viewer'),
          h('option', { value: 'admin', selected: u.isAdmin }, 'Admin'))),
        h('td', {}, h('select', { onchange: async e => {
            await api(`/api/admin/users/${u.id}/quality`, { method: 'POST', body: { maxQuality: e.target.value || null } });
          } },
          h('option', { value: '', selected: !u.maxQuality }, 'No limit'),
          qualities.map(q => h('option', { value: q.id, selected: u.maxQuality === q.id }, q.label)))),
        h('td', {}, preferenceSelect(u.preferredQuality, async value => {
          try { await api(`/api/admin/users/${u.id}/preferred-quality`, { method: 'POST', body: { quality: value } }); }
          catch (err) { alert(err.message); }
        })),
        h('td', {}, new Date(u.createdUtc).toLocaleDateString()),
        h('td', { class: 'row' },
          u.lockedOut ? h('button', { class: 'secondary', onclick: async () => { await api(`/api/admin/users/${u.id}/unlock`, { method: 'POST' }); adminView(); } }, 'Unlock') : null,
          // Their lists as a file, to keep or to import as categories
          h('button', { class: 'secondary', title: `Save ${u.userName}'s lists as a spreadsheet file`, onclick: () =>
            download(`/api/admin/users/${u.id}/list-file`, 'mediariffle-lists.csv').catch(e => alert(e.message)) }, 'Lists'),
          // A one-time link for them to choose a new password (shown above the table, to send them)
          u.userName !== state.user.name ? h('button', { class: 'secondary', onclick: async () => {
            try { showResetLink(u.userName, (await api(`/api/admin/users/${u.id}/password-reset`, { method: 'POST' })).link); }
            catch (e) { alert(e.message); }
          } }, 'Reset password') : null,
          // For someone who lost their passkeys, authenticator and recovery codes
          u.mfa && u.userName !== state.user.name ? h('button', { class: 'secondary', onclick: async () => {
            if (!confirm(`Reset ${u.userName}'s two-step verification? Their passkeys, authenticator app and recovery codes stop working` +
              (u.isAdmin ? ', and they\'ll set it up again the next time they open Admin.' : '.'))) return;
            try { await api(`/api/admin/users/${u.id}/reset-mfa`, { method: 'POST' }); adminView(); } catch (e) { alert(e.message); }
          } }, 'Reset two-step') : null,
          u.userName !== state.user.name ? h('button', { class: 'danger', onclick: async () => {
            if (confirm(`Remove ${u.userName}?`)) { await api(`/api/admin/users/${u.id}`, { method: 'DELETE' }); adminView(); }
          } }, 'Remove') : null)))),
    h('h2', {}, 'Invites'),
    invites.length ? h('table', {}, h('tr', {}, h('th', {}, 'Role'), h('th', {}, 'Expires'), h('th', {}, 'Used'), h('th', {})),
      invites.map(i => h('tr', {},
        h('td', {}, i.isAdmin ? 'Admin' : 'Viewer'),
        h('td', {}, new Date(i.expiresUtc).toLocaleString()),
        h('td', {}, i.usedUtc ? new Date(i.usedUtc).toLocaleString() : '—'),
        h('td', {}, i.usedUtc ? null : h('button', { class: 'secondary', onclick: async () => { await api(`/api/admin/invites/${i.id}`, { method: 'DELETE' }); adminView(); } }, 'Revoke')))))
      : h('p', { class: 'muted' }, 'None yet.'),
    h('h2', {}, 'Playing now'),
    sessions.length ? h('table', {}, h('tr', {}, h('th', {}, 'User'), h('th', {}, 'File'), h('th', {}, 'Mode'), h('th', {}, 'Started')),
      sessions.map(s => h('tr', {}, h('td', {}, s.user), h('td', {}, h('a', { href: `#/play/${s.fileId}` }, `#${s.fileId}`)),
        h('td', { title: s.reason }, s.mode), h('td', {}, new Date(s.createdUtc).toLocaleTimeString()))))
      : h('p', { class: 'muted' }, 'Nothing is playing.'));
}

// ── Start ────────────────────────────────────────────────────────────────────

// Coming back from Google, the server says what happened in ?google=…; it's shown once on Sign in or Profile
const googleOutcome = new URLSearchParams(location.search).get('google');
let googleMessage = {
  linked: { ok: true, text: 'Your Google account is linked: you can now sign in with Google.' },
  taken: { text: 'That Google account is already linked to another MediaRiffle account.' },
  unknown: { text: 'That Google account isn\'t linked to a MediaRiffle account. Sign in with your user name and password, then link it under Profile.' },
  locked: { text: 'Too many failed sign-ins; try again in 15 minutes.' },
  cancelled: { text: 'Google sign-in was cancelled.' },
  failed: { text: 'Google sign-in didn\'t work; please try again.' },
}[googleOutcome] ?? null;
if (googleOutcome !== null) history.replaceState(null, '', location.pathname + location.hash);

function takeGoogleMessage() {
  const m = googleMessage;
  googleMessage = null;
  return m ? h('p', { class: m.ok ? 'ok' : 'error' }, m.text) : null;
}

addEventListener('hashchange', route);
loadState()
  // replaceState, not location.hash, so the page isn't routed twice
  .then(() => { if (googleMessage && state.user) history.replaceState(null, '', location.pathname + '#/profile'); })
  // After a reload, the music that was playing is back in the bar, paused where it was
  .then(() => { if (state.user && !/^#\/(play|listen)\//.test(location.hash)) music.restore(); })
  .then(route).catch(e => mount(view, errorBox(e)));
