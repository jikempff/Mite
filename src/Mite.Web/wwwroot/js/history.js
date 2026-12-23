// Undo and redo: the steps of a design. A step is the design's address text
// (design.js) without its camera, plus what an address cannot hold: the
// visitor's own mesh and the picked supports.

const LIMIT = 100;   // steps kept
const SAME_MS = 1000; // one slider moved again within this time (arrow keys) is one step

const samePicks = (a, b) => (a ? a.flat().join() : null) === (b ? b.flat().join() : null);
const sameStep = (a, b) => a.text === b.text && a.file === b.file && samePicks(a.picked, b.picked);

export class History {
  constructor() { this.steps = []; this.at = -1; this._from = null; this._when = 0; }

  get current() { return this.steps[this.at] || null; }
  get canUndo() { return this.at > 0; }
  get canRedo() { return this.at < this.steps.length - 1; }

  /** Notes a change the visitor made. `from` is the slider that made it, if any. A change drops the steps that were undone. */
  push(step, from = null, now = performance.now()) {
    if (this.current && sameStep(this.current, step)) return;
    const again = from && from === this._from && now - this._when < SAME_MS && this.canUndo && !this.canRedo;
    this._from = from; this._when = now;
    this.steps.length = this.at + 1;
    if (again) { this.steps[this.at] = step; return; }
    this.steps.push(step);
    if (this.steps.length > LIMIT) this.steps.shift();
    this.at = this.steps.length - 1;
  }

  /** Corrects the current step with what the app settled on (a seed that no longer exists is dropped, for example). */
  settle(step) { if (this.current) this.steps[this.at] = step; }

  /** Moves one step back (-1) or forward (+1) and returns it, or null at the end. */
  move(by) {
    if (!this.steps[this.at + by]) return null;
    this.at += by; this._from = null;
    return this.current;
  }

  /** What undo (-1) or redo (+1) would change, in the words of the panel; '' when there is nothing. */
  label(by, nameOf) {
    const a = this.steps[this.at], b = this.steps[this.at + by];
    return a && b ? changeName(a, b, nameOf) : '';
  }
}

const NAMES = { s: 'shape', p: 'shape size', c: 'loft point', m: 'analysis', n: 'net', l: 'layout', seed: 'seed', dir: 'seed direction', upright: 'upright laths' };

/** Names the difference between two steps: the largest thing that changed, since a new shape or net brings its settings along. */
export function changeName(a, b, nameOf) {
  if (a.file !== b.file) return NAMES.s;
  const x = new URLSearchParams(a.text), y = new URLSearchParams(b.text);
  const keys = [...new Set([...x.keys(), ...y.keys()])].filter((k) => x.get(k) !== y.get(k));
  for (const k of ['s', 'n']) if (keys.includes(k)) return NAMES[k];
  if (!keys.length) return 'supports';
  if (keys.length > 2) return `${keys.length} settings`;
  return keys.map((k) => NAMES[k] || nameOf(k)).join(', ');
}
