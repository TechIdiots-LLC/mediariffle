import { api } from './api.js';

// What's playing in a row: a category, one of the user's lists, a library, a show, an album or an artist, in order or shuffled.
// Kept per browser tab (sessionStorage), so a reload carries on and another tab has its own. Music plays in the
// player bar (music.js) while browsing goes on; video opens the video player.

const KEY = 'mediariffle.queue';
let audioHandler = null;

/** Who plays a queue that starts with music (the player bar), from the queue's index. */
export function onAudioQueue(fn) { audioHandler = fn; }

export function getQueue() {
  try { return JSON.parse(sessionStorage.getItem(KEY)) ?? null; } catch { return null; }
}

export function saveQueue(q) {
  try { q ? sessionStorage.setItem(KEY, JSON.stringify(q)) : sessionStorage.removeItem(KEY); } catch { }
}

export function clearQueue() { saveQueue(null); }

// Where an item of the queue plays: music in the player bar (by way of #/listen), video in the video player
export const pageFor = item => `#/${item.audio ? 'listen' : 'play'}/${item.id}`;

const ORDER_NAMES = { shuffle: 'Shuffle: ', smart: 'Smart shuffle: ' };

// `what`: { tag } | { list } | { library } | { show } | { album } | { artist }. `startId` starts at that item instead
// of the first (a track picked on an album page, an episode on a show's page, with the rest after it). One that
// isn't in the queue (hidden) plays by itself. `order`: '' (in order), 'shuffle' or 'smart'.
export async function startQueue(what, order, label, startId = null) {
  const params = new URLSearchParams(order ? { ...what, [order]: 'true' } : what);
  const items = await api(`/api/queue?${params}`);
  const found = items.findIndex(x => x.id === startId);
  if (startId !== null && found < 0) { clearQueue(); location.hash = `#/play/${startId}`; return; }
  if (!items.length) throw new Error('Nothing to play here yet.');
  playItems((ORDER_NAMES[order] ?? '') + label, items, startId);
}

// Plays these items ({ id, title, audio }) as they are, from `startId` or the first
export function playItems(label, items, startId = null) {
  if (!items.length) return;
  const index = Math.max(0, items.findIndex(x => x.id === startId));
  saveQueue({ label, items, index });
  if (items[index].audio && audioHandler) audioHandler(index);
  else location.hash = pageFor(items[index]);
}

// The queue's place for this file (the file being opened makes it current), or null if it isn't in the queue
export function positionOf(fileId) {
  const q = getQueue();
  if (!q) return null;
  let i = q.items[q.index]?.id === fileId ? q.index : q.items.findIndex(x => x.id === fileId);
  if (i < 0) return null;
  q.index = i;
  saveQueue(q);
  return { label: q.label, index: i, count: q.items.length, next: q.items[i + 1] ?? null, previous: q.items[i - 1] ?? null };
}
