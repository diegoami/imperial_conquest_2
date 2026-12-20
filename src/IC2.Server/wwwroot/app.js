'use strict';

const byId = (id) => document.getElementById(id);

const store = {
  get(key) {
    return sessionStorage.getItem('ic2.' + key) || '';
  },
  set(key, value) {
    if (value) {
      sessionStorage.setItem('ic2.' + key, value);
    } else {
      sessionStorage.removeItem('ic2.' + key);
    }
  },
};

const state = {
  scenarios: [],
  campaign: store.get('campaign'),
  mode: 'admin',
  feed: [],
  lastAction: new Map(),
  turnStarted: new Map(),
  timers: [],
  controller: null,
  consoleTimer: null,
  statusTimer: null,
  seatCampaign: store.get('seatCampaign'),
  seat: store.get('seat'),
  nation: null,
  orders: [],
  orderCount: 0,
};

async function request(path, token, options = {}) {
  const init = { method: options.method || 'GET', headers: { Authorization: 'Bearer ' + token } };
  if (options.body !== undefined) {
    init.headers['Content-Type'] = 'application/json';
    init.body = JSON.stringify(options.body);
  }

  const response = await fetch(path, init);
  const text = await response.text();
  let body = text;
  try {
    body = text ? JSON.parse(text) : null;
  } catch {
    body = text;
  }

  if (!response.ok) {
    throw new Error(`${response.status} ${response.statusText}: ${body && body.error ? body.error.message : text}`);
  }

  return body;
}

const admin = (path, options) => request(path, byId('admin-token').value.trim(), options);
const spectator = (path, options) => request(path, byId('spectator-token').value.trim(), options);
const seat = (path, options) => request(path, state.seat, options);

function showError(message) {
  byId('error').textContent = message;
  byId('error').hidden = false;
}

function clearError() {
  byId('error').hidden = true;
}

function fail(error) {
  showError(error.message || String(error));
}

function cell(...children) {
  const element = document.createElement('td');
  element.append(...children);
  return element;
}

function row(...cells) {
  const element = document.createElement('tr');
  element.append(...cells);
  return element;
}

function button(label, work) {
  const element = document.createElement('button');
  element.type = 'button';
  element.textContent = label;
  element.addEventListener('click', work);
  return element;
}

function time(value) {
  return value ? new Date(value).toLocaleTimeString() : '';
}

function announce(text) {
  byId('announcer').textContent = text;
}

function show(view) {
  for (const name of ['setup', 'campaign', 'console']) {
    byId(name).hidden = name !== view;
    byId('nav-' + name).setAttribute('aria-current', name === view ? 'page' : 'false');
  }
}

async function copyText(text, element) {
  const previous = element.textContent;
  try {
    await navigator.clipboard.writeText(text);
    element.textContent = 'Copied';
  } catch {
    element.textContent = 'Select the text below instead';
  }

  setTimeout(() => { element.textContent = previous; }, 1500);
}

function stopTimers() {
  for (const timer of state.timers) {
    clearTimeout(timer);
    clearInterval(timer);
  }

  state.timers = [];
}

function every(milliseconds, work) {
  state.timers.push(setInterval(() => work().catch(fail), milliseconds));
}

function configuration(nation, token) {
  const name = 'ic2-' + nation;
  const url = location.origin + '/mcp';
  return {
    json: JSON.stringify({ mcpServers: { [name]: { type: 'http', url, headers: { Authorization: 'Bearer ' + token } } } }, null, 2),
    command: `claude mcp add --transport http ${name} ${url} --header "Authorization: Bearer ${token}"`,
  };
}

function setup() {
  byId('admin-token').value = store.get('admin');
  byId('spectator-token').value = store.get('spectator');
  byId('seat-token').value = state.seat;
  byId('seat-campaign').value = state.seatCampaign;
  byId('admin-token').addEventListener('change', (event) => {
    store.set('admin', event.target.value.trim());
    clearError();
    if (event.target.value.trim())
      loadScenarios().then(loadCampaigns).then(() => openCampaign(state.campaign)).catch(fail);
  });
  byId('spectator-token').addEventListener('change', (event) => {
    store.set('spectator', event.target.value.trim());
    clearError();
  });
  byId('seat-token').addEventListener('change', clearError);

  byId('nav-setup').addEventListener('click', () => {
    stopTimers();
    show('setup');
  });
  byId('nav-campaign').addEventListener('click', () => {
    show('campaign');
    loadCampaigns().catch(() => { }).then(() => openCampaign(state.campaign)).catch(fail);
  });
  byId('nav-console').addEventListener('click', () => show('console'));

  byId('scenario').addEventListener('change', renderSetupSeats);
  byId('setup-form').addEventListener('submit', (event) => createCampaign(event).catch(fail));
  byId('campaign-select').addEventListener('change', (event) => openCampaign(event.target.value).catch(fail));
  byId('campaign-refresh').addEventListener('click', () => loadCampaigns().catch(fail));
  byId('mode').addEventListener('change', (event) => {
    state.mode = event.target.value;
    setControls();
    openCampaign(state.campaign).catch(fail);
  });
  byId('pause').addEventListener('click', () => control('pause'));
  byId('resume').addEventListener('click', () => control('resume'));
  byId('checkpoint').addEventListener('click', () => control('checkpoints'));
  byId('console-form').addEventListener('submit', (event) => {
    event.preventDefault();
    connectSeat().catch(fail);
  });
  byId('verb').addEventListener('change', renderVerbHelp);
  byId('send-order').addEventListener('click', () => sendOrder(byId('verb').value).catch(fail));
  byId('end-turn').addEventListener('click', () => sendOrder('end', false).catch(fail));
  for (const element of document.querySelectorAll('button.view')) {
    element.addEventListener('click', () => showView(element.dataset.view).catch(fail));
  }

  const params = new URLSearchParams(location.search);
  if (params.get('campaign')) {
    state.campaign = params.get('campaign');
    state.mode = params.get('mode') === 'spectator' ? 'spectator' : 'admin';
    byId('mode').value = state.mode;
    show('campaign');
  }

  setControls();
  if (byId('admin-token').value) {
    loadScenarios().then(loadCampaigns).then(() => openCampaign(state.campaign)).catch(fail);
  } else if (state.campaign) {
    openCampaign(state.campaign).catch(fail);
  }
}

async function control(path) {
  clearError();
  await admin(`/api/admin/campaigns/${state.campaign}/${path}`, { method: 'POST', body: {} });
  announce(`${path} done.`);
  await refreshTurns();
}

function setControls() {
  const hidden = state.mode === 'spectator';
  for (const id of ['pause', 'resume', 'checkpoint']) {
    byId(id).hidden = hidden;
  }
}

async function loadScenarios() {
  state.scenarios = await admin('/api/admin/scenarios');
  byId('scenario').replaceChildren(...state.scenarios.map((scenario) =>
    new Option(`${scenario.id}: ${scenario.name}${scenario.listed ? '' : ' (example)'}`, scenario.id)));
  renderSetupSeats();
}

function renderSetupSeats() {
  const scenario = state.scenarios.find((item) => item.id === byId('scenario').value);
  const rows = (scenario ? scenario.nations : []).map((nation) => {
    const kinds = document.createElement('select');
    kinds.dataset.nation = nation;
    kinds.setAttribute('aria-label', `Kind of the ${nation} seat`);
    for (const [value, label] of [['computer', 'computer'], ['llm', 'model'], ['human', 'human']]) {
      kinds.add(new Option(label, value));
    }

    return row(cell(nation), cell(kinds));
  });
  byId('setup-seats').querySelector('tbody').replaceChildren(...rows);
}

async function createCampaign(event) {
  event.preventDefault();
  clearError();
  const seats = {};
  for (const select of byId('setup-seats').querySelectorAll('select')) {
    if (select.value !== 'computer') {
      seats[select.dataset.nation] = select.value;
    }
  }

  const timeout = byId('llm-timeout').value;
  const seed = byId('seed').value;
  const created = await admin('/api/admin/campaigns', {
    method: 'POST',
    body: {
      scenarioId: byId('scenario').value,
      seats,
      battles: 'instant',
      llmTurnTimeoutSeconds: timeout ? Number(timeout) : null,
      seed: seed ? Number(seed) : null,
    },
  });
  showCreated(created);
  announce(`Campaign ${created.campaign.campaignId} created.`);
}

function showCreated(created) {
  byId('created-id').textContent = created.campaign.campaignId;
  byId('created-open').replaceChildren(button('Open in the campaign view', () => {
    show('campaign');
    state.campaign = created.campaign.campaignId;
    loadCampaigns().catch(() => { }).then(() => openCampaign(state.campaign)).catch(fail);
  }));
  const rows = Object.entries(created.seatTokens).map(([nation, token]) => {
    const config = configuration(nation, token);
    const details = document.createElement('details');
    const summary = document.createElement('summary');
    summary.textContent = 'Show';
    const pre = document.createElement('pre');
    pre.textContent = config.json + '\n\n' + config.command + '\n';
    details.append(summary, pre);
    return row(
      cell(nation),
      cell(token),
      cell(
        button('Copy token', (element) => copyText(token, element.target)),
        button('Copy mcpServers JSON', (element) => copyText(config.json, element.target)),
        button('Copy Claude Code command', (element) => copyText(config.command, element.target)),
        details));
  });
  byId('tokens').querySelector('tbody').replaceChildren(...rows);
  byId('created').hidden = false;
}

async function loadCampaigns() {
  const list = await admin('/api/admin/campaigns');
  if (state.campaign && !list.some((info) => info.campaignId === state.campaign)) {
    list.push({ campaignId: state.campaign, scenarioId: 'not listed' });
  }

  byId('campaign-select').replaceChildren(...list.map((info) => new Option(`${info.campaignId} (${info.scenarioId})`, info.campaignId)));
  byId('campaign-select').value = state.campaign;
}

async function openCampaign(id) {
  stopTimers();
  state.campaign = id;
  store.set('campaign', id);
  state.feed = [];
  state.lastAction.clear();
  state.turnStarted.clear();
  byId('feed').replaceChildren();
  byId('spectator-link').hidden = !id;
  if (!id) {
    byId('turn-banner').textContent = 'No campaign selected.';
    byId('seats').querySelector('tbody').replaceChildren();
    return;
  }

  byId('spectator-link').href = `${location.origin}${location.pathname}?campaign=${encodeURIComponent(id)}&mode=spectator`;
  await refreshTurns();
  await refreshFeed();
  every(1000, refreshFeed);
  every(5000, refreshTurns);
}

async function refreshTurns() {
  if (!state.campaign) {
    return;
  }

  const turns = state.mode === 'spectator'
    ? await spectator(`/api/spectator/campaigns/${state.campaign}`)
    : await admin(`/api/admin/campaigns/${state.campaign}/turns`);
  const parts = [`Active seat: ${turns.activeNationId || 'none'}`, `${turns.seq} submissions`];
  if (turns.isPaused) {
    parts.push('paused');
  }

  if (turns.isGameOver) {
    parts.push('game over');
  }

  byId('turn-banner').textContent = `${turns.campaignId}: ${parts.join(', ')}.`;
  byId('seats').querySelector('tbody').replaceChildren(...turns.seats.map((seat) => {
    const phase = cell(seat.phase);
    phase.dataset.phase = seat.phase;
    const deadline = seat.deadlineUtc ? `${time(seat.deadlineUtc)}, ${Math.ceil(seat.remainingSeconds)} s left` : '';
    return row(cell(seat.name), cell(seat.kind), phase, cell(time(seat.turnStartedUtc || state.turnStarted.get(seat.nationId))), cell(deadline), cell(state.lastAction.get(seat.nationId) || ''));
  }));
}

async function refreshFeed() {
  if (!state.campaign) {
    return;
  }

  const cursor = state.feed.length ? state.feed[state.feed.length - 1].index : 0;
  const read = state.mode === 'spectator' ? spectator : admin;
  const events = await read(`/api/admin/campaigns/${state.campaign}/feed?afterIndex=${cursor}`);
  for (const event of events) {
    state.feed.push(event);
    state.lastAction.set(event.actor, `${time(event.timeUtc)} ${describe(event)}`);
    if (event.kind === 'turn_started') {
      state.turnStarted.set(event.actor, event.timeUtc);
    }

    if (event.kind === 'computer_seats_played') {
      for (const seat of (event.data.seats || '').split(',')) {
        state.lastAction.set(seat, `${time(event.timeUtc)} played by the computer`);
      }
    }

    appendFeed(byId('feed'), event);
    announce(`${event.actor}: ${describe(event)}.`);
  }

  if (events.length) {
    await refreshTurns();
  }
}

function describe(event) {
  const data = event.data || {};
  switch (event.kind) {
    case 'turn_started': return 'turn started';
    case 'turn_ended': return 'turn ended';
    case 'auto_pass': return 'turn passed by the clock';
    case 'order': return `${data.verb} accepted`;
    case 'order_rejected':
    case 'order_refused': return `${data.verb} refused (${data.code})`;
    case 'computer_seats_played': return `computer seats played: ${data.seats}`;
    case 'seat_fallen': return 'fell';
    case 'seat_handed_over': return `handed over as ${data.kind}`;
    case 'campaign_started': return 'campaign started';
    case 'campaign_ended': return 'campaign ended';
    case 'checkpoint': return `checkpoint ${data.file}`;
    case 'checkpoint_refused': return 'checkpoint refused';
    case 'paused': return 'paused';
    case 'resumed': return 'resumed';
    default: return event.kind;
  }
}

function appendFeed(list, event) {
  const item = document.createElement('li');
  item.textContent = `${time(event.timeUtc)} ${event.actor}: ${describe(event)}`;
  list.append(item);
  while (list.children.length > 200) {
    list.firstElementChild.remove();
  }

  list.scrollTop = list.scrollHeight;
}

async function connectSeat() {
  clearError();
  if (state.controller) {
    state.controller.abort();
  }

  clearTimeout(state.consoleTimer);
  state.seatCampaign = byId('seat-campaign').value.trim();
  state.seat = byId('seat-token').value.trim();
  store.set('seatCampaign', state.seatCampaign);
  store.set('seat', state.seat);
  const me = await seat(`/api/campaigns/${state.seatCampaign}/me`);
  state.nation = me.nationId;
  byId('console-body').hidden = false;
  renderStatus(me.status);
  await loadReference();
  startConsoleFeed();
  announce(`Connected as ${me.nationId}.`);
}

function renderStatus(status) {
  const seasons = ['Spring', 'Summer', 'Autumn', 'Winter'];
  const calendar = status.calendar;
  const you = status.you;
  byId('console-status').textContent =
    `You are ${you.name} (${you.nationId}). ${seasons[calendar.season] || ''}, week ${calendar.week}, ${calendar.yearBc} BC. ` +
    `Active seat: ${status.activeNationId || 'none'}.${status.isGameOver ? ' The game is over.' : ''}${status.battleOpen ? ' A battle is open.' : ''} ` +
    `Treasury ${you.treasury}, unity ${you.unity}, tax ${you.taxRatePercent}% with a base of ${you.taxBase}. ` +
    `${you.cities} cities, ${you.armies} armies, ${you.fleets} fleets.`;
  const decisions = status.decisions || [];
  byId('decisions').hidden = decisions.length === 0;
  byId('decision-list').replaceChildren(...decisions.map((decision) => {
    const item = document.createElement('li');
    const text = document.createElement('p');
    text.textContent = decision.text;
    item.append(text);
    const answers = decision.kind === 'peace_treaty'
      ? [['peace-yes', 'Accept peace'], ['peace-no', 'Refuse peace']]
      : [['accept-offer', 'Accept offer'], ['decline-offer', 'Decline offer']];
    for (const [verb, label] of answers) {
      item.append(button(label, () => sendOrder(verb, false).catch(fail)));
    }

    return item;
  }));
}

async function loadReference() {
  const rules = await seat(`/api/campaigns/${state.seatCampaign}/views/rules?topic=orders`);
  state.orders = rules.orders;
  byId('verb').replaceChildren(...rules.orders.map((order) => new Option(order.verb, order.verb)));
  byId('order-reference').querySelector('tbody').replaceChildren(...rules.orders.map((order) =>
    row(cell(order.verb), cell(order.arguments.map(argumentsText).join(', ') || 'none'))));
  renderVerbHelp();
}

function argumentsText(shape) {
  return `${shape.name} (${shape.kind}${shape.required ? '' : ', optional'})`;
}

function renderVerbHelp() {
  const order = state.orders.find((item) => item.verb === byId('verb').value);
  byId('verb-help').textContent = order && order.arguments.length
    ? `Arguments: ${order.arguments.map(argumentsText).join(', ')}.`
    : 'This order takes no arguments.';
}

async function sendOrder(verb, withArguments = true) {
  clearError();
  const text = withArguments ? byId('arguments').value.trim() : '';
  let args = null;
  if (text && text !== '{}') {
    try {
      args = JSON.parse(text);
    } catch (error) {
      byId('outcome').textContent = `The arguments are not JSON: ${error.message}`;
      return;
    }
  }

  const outcome = await seat(`/api/campaigns/${state.seatCampaign}/orders`, {
    method: 'POST',
    body: { verb, arguments: args, request_id: `console-${Date.now()}-${state.orderCount++}` },
  });
  byId('outcome').textContent = outcome.accepted
    ? `Accepted: ${(outcome.lines || []).join(' ')}`
    : `Refused (${outcome.code}): ${outcome.message || ''}`;
  announce(outcome.accepted ? `${verb} accepted.` : `${verb} refused: ${outcome.code}.`);
}

async function showView(view) {
  byId('view').textContent = JSON.stringify(await seat(`/api/campaigns/${state.seatCampaign}/views/${view}`), null, 2);
}

async function readEvents(stream, onEvent) {
  const reader = stream.getReader();
  const decoder = new TextDecoder();
  let buffer = '';
  for (;;) {
    const { value, done } = await reader.read();
    if (done) {
      return;
    }

    buffer += decoder.decode(value, { stream: true });
    for (let cut = buffer.indexOf('\n\n'); cut >= 0; cut = buffer.indexOf('\n\n')) {
      const frame = buffer.slice(0, cut);
      buffer = buffer.slice(cut + 2);
      const data = frame.split('\n').filter((line) => line.startsWith('data:')).map((line) => line.slice(5).trim()).join('\n');
      if (data) {
        onEvent(JSON.parse(data));
      }
    }
  }
}

function startConsoleFeed() {
  const controller = new AbortController();
  state.controller = controller;
  byId('console-feed').replaceChildren();
  const run = async () => {
    try {
      const response = await fetch(`/api/campaigns/${state.seatCampaign}/feed?afterIndex=0`, {
        headers: { Authorization: 'Bearer ' + state.seat, Accept: 'text/event-stream' },
        signal: controller.signal,
      });
      if (!response.ok) {
        throw new Error(`${response.status} ${response.statusText}`);
      }

      await readEvents(response.body, (event) => {
        appendFeed(byId('console-feed'), event);
        announce(`${event.actor}: ${describe(event)}.`);
        if (event.actor === state.nation || event.kind === 'turn_started') {
          clearTimeout(state.statusTimer);
          state.statusTimer = setTimeout(
            () => seat(`/api/campaigns/${state.seatCampaign}/me`).then((me) => renderStatus(me.status)).catch(fail),
            400);
        }
      });
    } catch (error) {
      if (error.name !== 'AbortError') {
        showError(`The feed closed: ${error.message}`);
      }
    }

    if (!controller.signal.aborted) {
      state.consoleTimer = setTimeout(run, 2000);
    }
  };

  run();
}

setup();
