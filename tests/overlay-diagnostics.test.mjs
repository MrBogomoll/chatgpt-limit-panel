import { test } from 'node:test';
import assert from 'node:assert/strict';
import { spawnSync } from 'node:child_process';
import { mkdtemp, mkdir, writeFile, utimes, rm } from 'node:fs/promises';
import { tmpdir } from 'node:os';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { verifyOverlayState } from '../overlay/verify-live.mjs';

const checker = fileURLToPath(new URL('../overlay/verify-live.mjs', import.meta.url));

function healthyState() {
  return {
    visible: true, paused: false, compact: true, preferredCompact: true,
    process: process.pid, owner: 0, ownerProcess: 0, target: 100, foreground: 100,
    targetVisible: true, topmost: false, targetTopmost: false,
    dpi: 96, client: { x: 100, y: 200, width: 1000, height: 800 },
    panel: { x: 103, y: 775, width: 46, height: 115 },
    noActivate: true, clickThrough: false, clickToToggle: true,
    view: { rows: [{ period: '5 ч', value: '28%' }, { period: 'Нед.', value: '89%' }] },
  };
}

test('diagnostics keeps fixed dimensions when the shared stale label appears, including unknown quota', () => {
  for(const [mode,base] of [['full',169],['compact',115],['ultra',32]]) {
    for(const global of [false,true]) {
      const state={...healthyState(),mode,compact:mode!=='full',view:{rows:[{marker:global?'':'stale'},{marker:global?'':'stale'}],stale:global}};
      state.panel={...state.panel,y:890-base,height:base};
      assert.equal(verifyOverlayState(state,{updatedAt:Date.now()}).result,'PASS');
    }
  }
});

test('diagnostics accepts saved manual placement within the client and rejects overflow', () => {
  const state={...healthyState(),sidebar:{pinned:true,position:1}};
  state.panel.y=state.client.y+state.client.height-state.panel.height;
  assert.equal(verifyOverlayState(state,{updatedAt:Date.now()}).result,'PASS');
  state.panel.y++;
  assert.throws(()=>verifyOverlayState(state,{updatedAt:Date.now()}),/client bounds/i);
});

test('diagnostics accepts the explicit ultracompact geometry and rejects invalid or inconsistent mode reports', () => {
  const state={...healthyState(),mode:'ultra',preferredMode:'ultra'};
  state.panel={...state.panel,y:858,height:32};
  assert.equal(verifyOverlayState(state,{updatedAt:Date.now()}).result,'PASS');
  assert.throws(()=>verifyOverlayState({...state,mode:'invalid'},{updatedAt:Date.now()}),/mode/i);
  assert.throws(()=>verifyOverlayState({...state,compact:false},{updatedAt:Date.now()}),/mode/i);
  assert.throws(()=>verifyOverlayState({...state,panel:{...state.panel,y:790,height:100}},{updatedAt:Date.now()}),/height/i);
});

async function runChecker(t, state, ageMs = 0) {
  const directory = await mkdtemp(path.join(tmpdir(), 'quota diagnostics тест '));
  t.after(() => rm(directory, { recursive: true, force: true }));
  const stateDirectory = path.join(directory, 'ChatGPTLimitPanel');
  await mkdir(stateDirectory);
  const stateFile = path.join(stateDirectory, 'state.json');
  await writeFile(stateFile, '\uFEFF' + JSON.stringify(state));
  if (ageMs) {
    const timestamp = new Date(Date.now() - ageMs);
    await utimes(stateFile, timestamp, timestamp);
  }
  return spawnSync(process.execPath, [checker], {
    env: { ...process.env, LOCALAPPDATA: directory },
    encoding: 'utf8', windowsHide: true, timeout: 5000,
  });
}

test('diagnostics accepts optional reset extension heights only when explicitly enabled', () => {
  for (const [mode,base,extra] of [['full',169,54],['compact',115,31],['ultra',32,19]]) {
    const state={...healthyState(),mode,compact:mode!=='full',showResets:true};
    state.panel={...state.panel,y:890-base-extra,height:base+extra};
    assert.equal(verifyOverlayState(state,{updatedAt:Date.now()}).result,'PASS');
    assert.throws(()=>verifyOverlayState({...state,showResets:false},{updatedAt:Date.now()}),/height/i);
  }
});

test('diagnostics accounts for credits with and without the reset extension in every mode', () => {
  for (const [mode,base,resets,credits] of [['full',169,54,40],['compact',115,31,38],['ultra',32,19,24]]) {
    for (const showResets of [false,true]) {
      const height=base+credits+(showResets?resets:0);
      const state={...healthyState(),mode,compact:mode!=='full',showResets,showCredits:true};
      state.panel={...state.panel,y:890-height,height};
      assert.equal(verifyOverlayState(state,{updatedAt:Date.now()}).result,'PASS');
      assert.throws(()=>verifyOverlayState({...state,showCredits:false},{updatedAt:Date.now()}),/height/i);
    }
  }
});

test('diagnostics CLI accepts a fresh state for this live Node process on every platform', async t => {
  const result = await runChecker(t, healthyState());
  assert.ifError(result.error);
  assert.equal(result.status, 0, result.stderr);
  assert.equal(result.stderr, '');
  assert.deepEqual(JSON.parse(result.stdout), {
    result: 'PASS', visible: true, compact: true, preferredCompact: true,
    dpi: 96, owner: 0, rows: healthyState().view.rows,
  });
});

test('diagnostics CLI rejects a fresh saved state after its own reported process has exited', async t => {
  const exited = spawnSync(process.execPath, ['-e', 'process.stdout.write(String(process.pid))'], {
    encoding: 'utf8', windowsHide: true, timeout: 5000,
  });
  assert.ifError(exited.error);
  assert.equal(exited.status, 0, exited.stderr);
  const state = { ...healthyState(), process: Number(exited.stdout) };
  const result = await runChecker(t, state);
  assert.ifError(result.error);
  assert.notEqual(result.status, 0, 'a stale file must not prove a stopped process is live');
  assert.equal(result.stdout, '');
  assert.match(result.stderr, /process.*(not running|not alive|stopped)/i);
});

test('diagnostics CLI rejects state files older than ten seconds even while their process is alive', async t => {
  const result = await runChecker(t, healthyState(), 10001);
  assert.ifError(result.error);
  assert.notEqual(result.status, 0, 'old diagnostic state must not produce PASS');
  assert.equal(result.stdout, '');
  assert.match(result.stderr, /state.*(stale|old|recent|updated)/i);
});

test('diagnostics CLI keeps rejecting a panel outside the left navigation rail', async t => {
  const state = healthyState();
  state.panel.x = 200;
  const result = await runChecker(t, state);
  assert.notEqual(result.status, 0);
  assert.match(result.stderr, /rail/i);
});

test('diagnostics CLI keeps rejecting a panel that can activate itself', async t => {
  const result = await runChecker(t, { ...healthyState(), noActivate: false });
  assert.notEqual(result.status, 0);
  assert.match(result.stderr, /activate/i);
});

const instant = 1792866000000;
const fresh = { updatedAt: instant, now: instant };

function headerState(placement = 'menu', activeHeaderMode = 'full', scale = 1) {
  const start = (placement === 'menu' ? 374 : 197) * scale;
  const client = { x: -2100, y: -340, width: 990 * scale, height: 800 * scale };
  return {
    ...healthyState(), client, dpi: 96 * scale, showResets: true, showCredits: true,
    sidebar: {
      pinned: true, placement, headerMode: 'auto', activeHeaderMode,
      geometry: { row: placement, start, end: start + (activeHeaderMode === 'full' ? 400 : 170) * scale },
    },
    panel: {
      x: client.x + start, y: client.y + (placement === 'menu' ? 3 : 44) * scale,
      width: (activeHeaderMode === 'full' ? 374 : 156) * scale, height: 30 * scale,
    },
    clickToToggle: false, clickForDetails: true,
  };
}

function horizontalState(placement = 'menu', activeHeaderMode = 'full', scale = 1) {
  const state = headerState(placement, activeHeaderMode, scale);
  state.clickToToggle = true;
  state.clickForDetails = false;
  Object.assign(state.sidebar, { orientation: 'horizontal', pinned: placement !== 'free', headerMode: 'full' });
  if (activeHeaderMode === 'ultra') state.panel.width = 54 * scale;
  if (placement === 'free') {
    state.sidebar.geometry = null;
    state.panel.y = state.client.y + 420 * scale;
  } else {
    state.sidebar.geometry.end = state.sidebar.geometry.start + state.panel.width;
  }
  return state;
}

test('horizontal panels support pinned and free placement, all three sizes and automatic downsizing', () => {
  for (const placement of ['menu', 'chat', 'free']) {
    for (const [mode, preferences] of [['full', ['full']], ['compact', ['full', 'compact']], ['ultra', ['full', 'compact', 'ultra']]]) {
      for (const scale of [1, 1.25, 1.5, 2]) {
        const state = horizontalState(placement, mode, scale);
        for (const preference of preferences) {
          state.sidebar.headerMode = preference;
          const result = verifyOverlayState(state, fresh);
          assert.equal(result.orientation, 'horizontal');
          assert.equal(result.placement, placement);
          assert.equal(result.headerMode, preference);
          assert.equal(result.activeHeaderMode, mode);
        }
      }
    }
  }
});

test('compact and ultra widths track the actual number of quotas even with credits and resets enabled', () => {
  for (const [shortLayout, compact, ultra] of [[0, 156, 54], [1, 84, 46], [2, 156, 54]]) {
    for (const [mode, width] of [['compact', compact], ['ultra', ultra]]) {
      const state = horizontalState('free', mode, 1.5);
      state.shortLayout = shortLayout;
      state.panel.width = width * 1.5;
      assert.equal(verifyOverlayState(state, fresh).result, 'PASS');
      state.panel.width++;
      assert.throws(() => verifyOverlayState(state, fresh), /scaled width/i);
    }
  }
});

test('a vertical panel is free and retains the vertical height and left-click cycle', () => {
  const state = { ...healthyState(), clickForDetails: false,
    sidebar: { orientation: 'vertical', placement: 'free', pinned: false, headerMode: 'full', activeHeaderMode: null } };
  state.panel.x += 400;
  assert.equal(verifyOverlayState(state, fresh).orientation, 'vertical');
  state.panel.height = 30;
  assert.throws(() => verifyOverlayState(state, fresh), /scaled height/i);
});

test('hidden horizontal panels may be waiting for space with no current geometry', () => {
  const state = horizontalState('chat');
  state.visible = false;
  state.sidebar.activeHeaderMode = null;
  state.sidebar.geometry = null;
  assert.equal(verifyOverlayState(state, fresh).visible, false);
});

for (const [description, change, error] of [
  ['invalid orientation', s => { s.sidebar.orientation = 'diagonal'; }, /orientation/i],
  ['vertical pinning', s => { s.sidebar.orientation = 'vertical'; }, /vertical placement/i],
  ['missing placement', s => { delete s.sidebar.placement; }, /placement/i],
  ['legacy click action', s => { s.clickForDetails = true; }, /details/i],
  ['disabled left-click cycle', s => { s.clickToToggle = false; }, /toggle/i],
  ['obsolete auto preference', s => { s.sidebar.headerMode = 'auto'; }, /saved horizontal mode/i],
  ['obsolete partial mode', s => { s.sidebar.activeHeaderMode = 'partial'; }, /active mode/i],
  ['automatic upsizing', s => { s.sidebar.headerMode = 'compact'; }, /larger/i],
  ['missing slot', s => { s.sidebar.geometry = null; }, /chosen row/i],
  ['slot overflow', s => { s.sidebar.geometry.end--; }, /measured slot/i],
]) {
  test(`orientation-aware diagnostics rejects ${description}`, () => {
    const state = horizontalState();
    change(state);
    assert.throws(() => verifyOverlayState(state, fresh), error);
  });
}

test('a free horizontal panel must still stay inside the client and match the scaled height', () => {
  const state = horizontalState('free', 'compact');
  state.panel.x = state.client.x - 1;
  assert.throws(() => verifyOverlayState(state, fresh), /client bounds/i);
  state.panel.x = state.client.x + 5;
  state.panel.height++;
  assert.throws(() => verifyOverlayState(state, fresh), /scaled height/i);
});

test('legacy diagnostics checks both header rows and both effective modes at the target DPI', () => {
  for (const placement of ['menu', 'chat']) {
    for (const mode of ['full', 'partial']) {
      for (const scale of [1, 1.25, 1.5, 2]) {
        const state = headerState(placement, mode, scale);
        for (const preference of ['auto', mode]) {
          state.sidebar.headerMode = preference;
          const result = verifyOverlayState(state, fresh);
          assert.equal(result.placement, placement);
          assert.equal(result.headerMode, preference);
          assert.equal(result.activeHeaderMode, mode);
        }
      }
    }
  }
});

test('header widths reflect optional blocks, weekly only and the unlimited short window', () => {
  for (const [shortLayout, full, partial] of [[0, 224, 156], [1, 116, 84], [2, 178, 156]]) {
    for (const [showResets, showCredits, extra] of [[false, false, 0], [true, false, 86], [false, true, 64], [true, true, 150]]) {
      for (const [mode, width] of [['full', full + extra], ['partial', partial]]) {
        const state = { ...headerState('chat', mode, 1.25), shortLayout, showResets, showCredits };
        state.sidebar.headerMode = mode;
        state.panel.width = width * 1.25;
        state.sidebar.geometry.end = state.sidebar.geometry.start + state.panel.width;
        assert.equal(verifyOverlayState(state, fresh).result, 'PASS');
        state.panel.width--;
        assert.throws(() => verifyOverlayState(state, fresh), /scaled width/i);
      }
    }
  }
});

test('a hidden header can wait for a new measurement without an active mode', () => {
  const state = headerState('chat');
  state.visible = false;
  state.sidebar.activeHeaderMode = null;
  state.sidebar.geometry = null;
  state.panel = { x: 0, y: 0, width: 0, height: 0 };
  assert.equal(verifyOverlayState(state, fresh).visible, false);
});

test('legacy and current floating panels retain the free layout and click behavior', () => {
  for (const sidebar of [{ pinned: false }, { placement: 'free', pinned: false, headerMode: 'full', activeHeaderMode: null }]) {
    const state = { ...healthyState(), sidebar, clickForDetails: false };
    state.panel.x += 400;
    assert.equal(verifyOverlayState(state, fresh).result, 'PASS');
    state.panel.height = 30;
    assert.throws(() => verifyOverlayState(state, fresh), /scaled height/i);
  }
});

for (const [description, change, error] of [
  ['unknown placement', s => { s.sidebar.placement = 'other'; }, /placement/i],
  ['unpinning while in a header', s => { s.sidebar.pinned = false; }, /pinning/i],
  ['disabled details', s => { s.clickForDetails = false; }, /details/i],
  ['floating click behavior', s => { s.clickToToggle = true; }, /toggle/i],
  ['invalid preference', s => { s.sidebar.headerMode = 'ultra'; }, /saved header mode/i],
  ['missing active mode', s => { s.sidebar.activeHeaderMode = null; }, /active mode/i],
  ['ignoring a fixed mode', s => { s.sidebar.headerMode = 'partial'; }, /preference/i],
  ['unexpected height', s => { s.panel.height++; }, /scaled height/i],
  ['missing measurement', s => { s.sidebar.geometry = null; }, /chosen row/i],
  ['wrong row', s => { s.sidebar.geometry.row = 'chat'; }, /chosen row/i],
  ['invalid slot', s => { s.sidebar.geometry.end = Infinity; }, /slot bounds/i],
  ['left overflow', s => { s.panel.x--; }, /measured slot/i],
  ['right overflow', s => { s.sidebar.geometry.end = s.sidebar.geometry.start + 373; }, /measured slot/i],
  ['overlapping conversation text', s => { s.panel.y += 240; }, /header row/i],
]) {
  test(`header diagnostics rejects ${description}`, () => {
    const state = headerState();
    change(state);
    assert.throws(() => verifyOverlayState(state, fresh), error);
  });
}

test('diagnostics accepts the ten-second freshness boundary and rejects one millisecond beyond it', () => {
  assert.equal(verifyOverlayState(healthyState(), { ...fresh, updatedAt: instant - 10000 }).result, 'PASS');
  assert.throws(() => verifyOverlayState(healthyState(), { ...fresh, updatedAt: instant - 10001 }), /state.*stale/i);
});

test('diagnostics rejects a missing PID when the operating system returns ESRCH', () => {
  assert.throws(() => verifyOverlayState(healthyState(), {
    ...fresh, isProcessAlive() { throw Object.assign(new Error('no such process'), { code: 'ESRCH' }); },
  }), /process.*not running/i);
});

test('diagnostics fails closed when process liveness cannot be established', () => {
  assert.throws(() => verifyOverlayState(healthyState(), {
    ...fresh, isProcessAlive() { throw Object.assign(new Error('access denied'), { code: 'EPERM' }); },
  }), /liveness could not be checked/i);
  assert.throws(() => verifyOverlayState(healthyState(), { ...fresh, isProcessAlive: () => false }), /not running/i);
});

test('diagnostics requires a positive PID and a real update timestamp', () => {
  for (const pid of [undefined, 0, -1, 1.5, '123']) {
    assert.throws(() => verifyOverlayState({ ...healthyState(), process: pid }, fresh), /positive PID/i);
  }
  assert.throws(() => verifyOverlayState(healthyState(), { now: instant }), /state.*stale/i);
});

test('diagnostics accepts a live hidden panel while its target is unavailable', () => {
  const state = { ...healthyState(), visible: false, target: 0, foreground: 999,
    client: { x: 0, y: 0, width: 0, height: 0 }, panel: { x: 3, y: -210, width: 46, height: 100 } };
  assert.equal(verifyOverlayState(state, fresh).visible, false);
});

test('diagnostics accepts an inactive visible target when the panel follows its window band', () => {
  const state={...healthyState(),foreground:999};
  assert.equal(verifyOverlayState(state,fresh).visible,true);
  assert.equal(verifyOverlayState({...state,topmost:true,targetTopmost:true},fresh).result,'PASS');
});

for (const [description, change, message] of [
  ['cross-process ownership', state => { state.owner = 555; state.ownerProcess = 999; }, /cross-process owner/i],
  ['ownership by the ChatGPT target', state => { state.owner = state.target; state.ownerProcess = state.process; }, /ChatGPT must not own/i],
  ['click-through input', state => { state.clickThrough = true; }, /own clicks/i],
  ['disabled click toggling', state => { state.clickToToggle = false; }, /toggle compact/i],
  ['missing effective mode', state => { delete state.compact; }, /effective presentation/i],
  ['missing preferred mode', state => { delete state.preferredCompact; }, /saved preference/i],
  ['an invisible or minimized target', state => { state.targetVisible = false; }, /visible.*target/i],
  ['a globally topmost panel over a normal target', state => { state.topmost = true; }, /topmost|band/i],
  ['overlap of the avatar clearance', state => { state.panel.y = 791; }, /avatar free/i],
  ['wrong panel height', state => { state.panel.height = 99; }, /scaled height/i],
  ['a missing quota row', state => { state.view.rows.pop(); }, /2/],
]) {
  test(`diagnostics preserves rejection of ${description}`, () => {
    const state = healthyState();
    change(state);
    assert.throws(() => verifyOverlayState(state, fresh), message);
  });
}

for (const [description, change] of [
  ['negative panel width', state => { state.panel.width = -46; }],
  ['a non-finite coordinate', state => { state.panel.y = -Infinity; }],
  ['a panel above its client area', state => { state.panel.y = 0; }],
  ['a negative client width', state => { state.client.width = -1000; }],
  ['a non-boolean visibility flag', state => { state.visible = 'false'; }],
]) {
  test(`diagnostics rejects corrupted bounds: ${description}`, () => {
    const state = healthyState();
    change(state);
    assert.throws(() => verifyOverlayState(state, fresh));
  });
}
