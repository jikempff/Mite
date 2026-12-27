// Keyboard and screen reader behaviour the browser does not give by itself:
// chip groups as radio groups, the shape list as a listbox, and the keys of
// the 3D model. The look stays with the .on class; what a screen reader is
// told follows it.

const usable = (b) => !b.disabled && !b.closest('.hidden');

/** Arrow keys move the focus among `items`; Home and End go to the ends. Returns whether the key was one of them. */
function moveFocus(e, items) {
  const live = items.filter(usable), i = live.indexOf(document.activeElement);
  const to = { ArrowRight: i + 1, ArrowDown: i + 1, ArrowLeft: i - 1, ArrowUp: i - 1, Home: 0, End: live.length - 1 }[e.key];
  if (to === undefined || !live.length || e.ctrlKey || e.metaKey || e.altKey) return false;
  e.preventDefault();
  live[(to + live.length) % live.length].focus();
  return true;
}

/**
 * One tab stop per group, on the chosen chip. The arrows move the focus and Space or Enter choose:
 * a choice may trace a net for a second or more, so passing over a chip must not make it.
 */
export function radioGroups(root = document) {
  for (const g of root.querySelectorAll('[role=radiogroup]')) {
    const items = [...g.querySelectorAll('button')];
    const sync = () => {
      const live = items.filter(usable), stop = live.find((b) => b.classList.contains('on')) || live[0];
      for (const b of items) {
        b.setAttribute('aria-checked', b.classList.contains('on') ? 'true' : 'false');
        b.tabIndex = b === stop ? 0 : -1;
      }
    };
    for (const b of items) b.setAttribute('role', 'radio');
    new MutationObserver(sync).observe(g, { subtree: true, attributeFilter: ['class', 'disabled'] });
    g.addEventListener('keydown', (e) => moveFocus(e, items));
    sync();
  }
}

/** A button that opens a list of options: the open list takes the focus at the chosen one and gives it back when it closes. */
export function listbox(button, list) {
  const options = () => [...list.querySelectorAll('[role=option]')];
  list.addEventListener('keydown', (e) => { if (e.key === 'Tab') open(false); else moveFocus(e, options()); });
  function open(on) {
    const held = list.contains(document.activeElement);
    list.classList.toggle('hidden', !on); button.classList.toggle('open', on);
    button.setAttribute('aria-expanded', on ? 'true' : 'false');
    if (on) (options().find((o) => o.classList.contains('on')) || options()[0])?.focus({ preventScroll: true });
    else if (held) button.focus({ preventScroll: true });
  }
  return open;
}

/** The keys of the model while it has the focus. `act` = { turn, pan, zoom, view, lath, clear }. */
export function modelKeys(canvas, act) {
  canvas.addEventListener('keydown', (e) => {
    if (e.ctrlKey || e.metaKey || e.altKey) return;
    const arrow = { ArrowLeft: [-1, 0], ArrowRight: [1, 0], ArrowUp: [0, 1], ArrowDown: [0, -1] }[e.key];
    if (arrow) (e.shiftKey ? act.pan : act.turn)(...arrow);
    else if (e.key === '+' || e.key === '=') act.zoom(1 / 1.15);
    else if (e.key === '-' || e.key === '_') act.zoom(1.15);
    else if (e.key === 'Home') act.view();
    else if (e.key === 'n' || e.key === 'N') act.lath(1);
    else if (e.key === 'p' || e.key === 'P') act.lath(-1);
    else if (e.key === 'Escape') act.clear();
    else return;
    e.preventDefault();
  });
}
