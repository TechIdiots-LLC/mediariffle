// Admin → AI: the language model server MediaRiffle may ask (an Ollama, or anything with OpenAI's API), and a test of it.

import { api } from './api.js';
import { h, mount } from './dom.js';

// onChange: it was switched on or off, so what other pages offer may have changed
export function adminAiSection(onChange) {
  const box = h('div', { class: 'card' });

  const draw = s => {
    const field = (attrs) => h('input', { spellcheck: 'false', autocomplete: 'off', ...attrs });
    const enabled = h('input', { type: 'checkbox', checked: s.enabled });
    const kind = h('select', {}, h('option', { value: 'Ollama', selected: s.api === 'Ollama' }, 'Ollama'),
      h('option', { value: 'OpenAI', selected: s.api === 'OpenAI' }, 'OpenAI-style (llama.cpp, vLLM, LM Studio, OpenAI)'));
    const url = field({ value: s.url, placeholder: 'http://server:11434', size: 34 });
    const backup = field({ value: s.backupUrl, placeholder: 'none', size: 34 });
    const model = field({ value: s.model, placeholder: 'qwen3:8b', size: 24 });
    const key = field({ type: 'password', autocomplete: 'new-password', placeholder: s.hasKey ? 'saved; type to replace it' : 'none', size: 24 });
    const think = h('select', {}, [['', 'The model\'s own'], ['off', 'Off'], ['low', 'Low'], ['medium', 'Medium'], ['high', 'High']]
      .map(([v, name]) => h('option', { value: v, selected: s.think === v }, name)));
    const context = h('input', { type: 'number', min: 2048, max: 1048576, step: 1024, value: s.context ?? '', placeholder: 'server\'s own' });
    const timeout = h('input', { type: 'number', min: 10, max: 1800, value: s.timeoutSeconds });
    const note = h('div', { role: 'status' });
    const say = (text, cls = 'muted') => mount(note, h('p', { class: cls }, text));

    const save = async (forgetKey = false) => {
      const saved = await api('/api/admin/llm', { method: 'PUT', body: {
        enabled: enabled.checked, api: kind.value, url: url.value, backupUrl: backup.value, model: model.value, think: think.value,
        context: context.value ? +context.value : null, timeoutSeconds: +timeout.value, key: forgetKey ? '' : key.value || null } });
      if (saved.enabled !== s.enabled) await onChange();
      return draw(saved);
    };
    const act = work => async () => {
      box.inert = true;
      try { await work(); } catch (e) { say(e.message, 'error'); } finally { box.inert = false; }
    };

    mount(box,
      h('p', { class: 'muted' }, 'A language model on a server of yours (or a hosted one) that MediaRiffle may ask. It\'s sent what it needs to answer: ' +
        'what the user typed, and names from the library with that user\'s ratings. Never the files.'),
      h('div', { class: 'form-wide' },
        h('label', { class: 'row' }, enabled, 'On'),
        h('label', {}, 'Server', kind),
        h('label', {}, 'Address', url),
        h('label', { title: 'Asked when the address above can\'t be reached, takes too long or fails: same kind of server, model and key' }, 'Backup address', backup),
        h('label', {}, 'Model', model),
        h('label', {}, 'API key', h('span', { class: 'row' }, key,
          s.hasKey ? h('button', { class: 'secondary', onclick: act(() => save(true)) }, 'Forget the key') : null)),
        h('label', { title: 'More thinking is slower, and may choose better' }, 'Thinking', think),
        h('label', { title: 'How much the model can read and write at once. More lets it choose from more songs.' }, 'Context (tokens)', context),
        h('label', { title: 'Loading the model included' }, 'Answer within (seconds)', timeout)),
      h('div', { class: 'row' },
        h('button', { onclick: act(async () => { const say = await save(); say('Saved.', 'ok'); }) }, 'Save'),
        h('button', { class: 'secondary', onclick: act(async () => {
          const say = await save();
          box.inert = true;
          say('Asking the model…');
          const results = await api('/api/admin/llm/test', { method: 'POST' });
          mount(box.querySelector('[role=status]'), results.map(r => h('p', { class: r.ok ? 'ok' : 'error' }, `${r.ok ? '✓' : '✗'} ${r.message.startsWith(r.url) ? '' : `${r.url}: `}${r.message}`)));
        }) }, 'Save and test')),
      note);
    return say;
  };

  api('/api/admin/llm').then(draw).catch(e => mount(box, h('p', { class: 'error' }, e.message)));
  return box;
}
