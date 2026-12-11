// For a widget whose content may not fit its size: every few seconds each scrolling box moves to its next screenful,
// then back to the top. A finger on the widget holds the paging, so you can swipe up and down yourself.
const HOLD_MS = 20_000;

export function autoPage(host, scrollers, seconds) {
  let heldUntil = 0;
  const hold = () => { heldUntil = Date.now() + HOLD_MS; };
  for (const type of ['pointerdown', 'touchstart', 'touchmove', 'wheel']) host.addEventListener(type, hold, { passive: true });
  if (!(seconds > 0)) return () => {};
  const timer = setInterval(() => {
    if (document.hidden || Date.now() < heldUntil) return;
    for (const box of scrollers()) {
      const view = box.clientHeight, at = box.scrollTop, max = box.scrollHeight - view;
      if (!view || max <= 4) continue;
      let top = 0;
      if (at < max - 2) {
        // start the next screenful at the first item that doesn't fit now
        // a child laid out as display: contents has no box of its own: its children are the items
        const items = [...box.children].flatMap((c) => (c.offsetHeight ? [c] : [...c.children]));
        const cut = items.find((c) => c.offsetTop + c.offsetHeight > at + view + 1);
        top = cut && cut.offsetTop > at + 1 ? cut.offsetTop : at + view;
      }
      box.scrollTo({ top, behavior: 'smooth' });
    }
  }, Math.max(3, seconds) * 1000);
  return () => clearInterval(timer);
}
