import assert from 'node:assert/strict';
import { readFileSync, statSync } from 'node:fs';
import { homedir } from 'node:os';
import path from 'node:path';
import { pathToFileURL } from 'node:url';

function processIsAlive(pid) {
  process.kill(pid, 0); // Signal zero checks existence without stopping or changing the process.
  return true;
}

// Ordered from largest to smallest. A tight space can only move the active mode down this list.
const displayModes = ['full', 'compact', 'ultra'];

function verifyHorizontalBounds(state, shortLayout) {
  const { client, panel, sidebar } = state;
  const { orientation, placement, headerMode, activeHeaderMode, geometry } = sidebar;
  if (orientation === undefined) {
    assert(['full', 'partial'].includes(activeHeaderMode), 'visible header must report its active mode');
    assert(headerMode === 'auto' || headerMode === activeHeaderMode, 'active header mode must match the explicit preference');
  } else {
    assert(displayModes.includes(activeHeaderMode), 'visible horizontal panel must report its active mode');
    assert(displayModes.indexOf(activeHeaderMode) >= displayModes.indexOf(headerMode),
      'active horizontal mode cannot be larger than the saved preference');
  }

  // HeaderPanelWidth uses DIPs, while the slot and the diagnostic rectangles are in physical pixels.
  const scale = state.dpi / 96;
  const fullWidth = 116 + [108, 0, 62][shortLayout] + (state.showResets ? 86 : 0) + (state.showCredits ? 64 : 0);
  const compactWidth = shortLayout === 1 ? 84 : 156;
  const ultraWidth = shortLayout === 1 ? 46 : 54;
  const width = activeHeaderMode === 'full' ? fullWidth : activeHeaderMode === 'ultra' ? ultraWidth : compactWidth;
  assert(Math.abs(panel.width - width * scale) < 1, 'horizontal panel must use the expected scaled width');
  assert(Math.abs(panel.height - 30 * scale) < 1, 'horizontal panel must use the expected scaled height');

  if (placement === 'free') return;
  assert.equal(geometry?.row, placement, 'header slot must belong to the chosen row');
  const { start, end } = geometry;
  assert(Number.isFinite(start) && Number.isFinite(end) && start >= 0 && end > start,
    'header slot bounds must be finite and ordered');
  const x = panel.x - client.x;
  assert(x >= start - 1e-6 && x + panel.width <= end + 1e-6, 'header panel must fit inside the measured slot');
  const centerY = (panel.y - client.y + panel.height / 2) / scale;
  assert(placement === 'menu' ? centerY <= 48 : centerY >= 35 && centerY <= 97,
    'header panel must stay in the selected header row');
}

export function verifyOverlayState(state, { isProcessAlive = processIsAlive, updatedAt, now = Date.now() } = {}) {
  assert(state && typeof state === 'object', 'overlay state must be an object');
  assert(Number.isSafeInteger(state.process) && state.process > 0, 'overlay process must report a positive PID');
  let alive = false;
  try { alive = isProcessAlive(state.process) === true; }
  catch (error) {
    if (error.code !== 'ESRCH') throw new Error(`overlay process liveness could not be checked: ${error.message}`);
  }
  assert(alive, `overlay process ${state.process} is not running`);
  assert(Number.isFinite(updatedAt) && Number.isFinite(now) && now - updatedAt <= 10_000,
    'overlay state is stale: the state file must have been updated within ten seconds');
  assert(state.owner===0||state.ownerProcess===state.process,'overlay must not attach UI input queues through a cross-process owner');
  assert(state.owner===0||state.owner!==state.target,'ChatGPT must not own the overlay window');
  assert.equal(state.noActivate,true,'overlay must not activate itself');
  assert.equal(state.clickThrough,false,'panel must receive its own clicks instead of forwarding them to ChatGPT');
  const { placement, orientation } = state.sidebar ?? {};
  const pinned = placement === 'menu' || placement === 'chat';
  const legacyHeader = orientation === undefined && pinned;
  const horizontal = orientation === 'horizontal' || legacyHeader;
  if (placement !== undefined || orientation !== undefined) {
    assert(pinned || placement === 'free', 'invalid panel placement');
    assert.equal(state.sidebar.pinned, pinned, 'pinning must match the selected placement');
    assert.equal(state.clickForDetails, legacyHeader, 'only legacy headers should open details on left click');
  }
  if (orientation !== undefined) {
    assert(['horizontal', 'vertical'].includes(orientation), 'invalid panel orientation');
    assert(!pinned || horizontal, 'vertical placement must be free');
    if (horizontal) assert(displayModes.includes(state.sidebar.headerMode), 'invalid saved horizontal mode');
    else assert(state.sidebar.activeHeaderMode == null, 'vertical panels cannot have an active horizontal mode');
  }
  if (legacyHeader) {
    assert.equal(state.clickToToggle, false, 'a click on the header must not toggle the floating view');
    assert(['auto', 'full', 'partial'].includes(state.sidebar.headerMode), 'invalid saved header mode');
  } else {
    assert.equal(state.clickToToggle,true,'panel must allow a click to toggle compact mode');
  }
  assert.equal(typeof state.compact,'boolean','effective presentation must be reported');
  assert.equal(typeof state.preferredCompact,'boolean','saved preference must be reported');
  assert.equal(typeof state.visible,'boolean','overlay visibility must be reported');
  const mode=state.mode??(state.compact?'compact':'full');
  assert(displayModes.includes(mode),'effective mode must be full, compact or ultra');
  assert.equal(state.compact,mode!=='full','effective mode must match legacy presentation flag');
  if(state.preferredMode!==undefined) {
    assert(displayModes.includes(state.preferredMode),'saved mode must be valid');
    assert.equal(state.preferredCompact,state.preferredMode!=='full','saved mode must match legacy preference flag');
  }
  if(state.visible) {
    assert(Number.isFinite(state.dpi) && state.dpi > 0, 'visible overlay must report a positive DPI');
    for (const [name, rectangle] of [['client', state.client], ['panel', state.panel]]) {
      assert(rectangle && ['x', 'y', 'width', 'height'].every(key => Number.isFinite(rectangle[key]))
        && rectangle.width > 0 && rectangle.height > 0, `${name} bounds must be finite with positive dimensions`);
    }
    assert.equal(state.targetVisible,true,'only show on a visible, restored target');
    assert.equal(typeof state.topmost,'boolean','panel must report its topmost band');
    assert.equal(typeof state.targetTopmost,'boolean','target must report its topmost band');
    assert.equal(state.topmost,state.targetTopmost,'panel must follow the target topmost band');
    const { panel, client } = state;
    assert(panel.x >= client.x && panel.y >= client.y && panel.x + panel.width <= client.x + client.width
      && panel.y + panel.height <= client.y + client.height, 'panel must stay within client bounds');
    if(state.showResets!==undefined)assert.equal(typeof state.showResets,'boolean','reset visibility must be a boolean');
    if(state.showCredits!==undefined)assert.equal(typeof state.showCredits,'boolean','credit visibility must be a boolean');
    const shortLayout=state.shortLayout??0;
    assert([0,1,2].includes(shortLayout),'short-block layout must be normal, hidden or unlimited');
    if (horizontal) {
      verifyHorizontalBounds(state, shortLayout);
    } else {
      if(state.sidebar?.pinned!==false)assert(state.panel.x+state.panel.width<=state.client.x+52*state.dpi/96,'stay within rail');
      if(state.sidebar?.pinned!==false&&state.sidebar?.position==null)assert(state.panel.y+state.panel.height<=state.client.y+state.client.height-110*state.dpi/96,'leave update button and avatar free');
      const expectedHeight=(shortLayout===1?{full:96,compact:68,ultra:20}:shortLayout===2?{full:139,compact:111,ultra:44}:{full:169,compact:115,ultra:32})[mode]
        +(state.showResets===true?{full:54,compact:31,ultra:19}[mode]:0)
        +(state.showCredits===true?{full:40,compact:38,ultra:24}[mode]:0);
      assert(Math.abs(state.panel.height-expectedHeight*state.dpi/96)<1,'effective mode must use the expected scaled height');
    }
  }
  assert.equal(state.view.rows.length,2);
  const result={result:'PASS',visible:state.visible,compact:state.compact,preferredCompact:state.preferredCompact,dpi:state.dpi,owner:state.owner,rows:state.view.rows};
  if (orientation !== undefined) result.orientation = orientation;
  if (orientation !== undefined || legacyHeader) result.placement = placement;
  if (horizontal) Object.assign(result, { headerMode: state.sidebar.headerMode, activeHeaderMode: state.sidebar.activeHeaderMode });
  return result;
}

function run() {
  try {
    const localData = process.env.LOCALAPPDATA || path.join(homedir(), 'AppData', 'Local');
    const stateFile = path.join(localData, 'ChatGPTLimitPanel', 'state.json');
    const state = JSON.parse(readFileSync(stateFile, 'utf8').replace(/^\uFEFF/, ''));
    const result = verifyOverlayState(state, { updatedAt: statSync(stateFile).mtimeMs });
    process.stdout.write(JSON.stringify(result) + '\n');
  } catch (error) {
    process.stderr.write(`Overlay diagnostics failed: ${error.message}\n`);
    process.exitCode = 1;
  }
}

if (process.argv[1] && pathToFileURL(path.resolve(process.argv[1])).href === import.meta.url) run();
