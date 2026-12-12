const theme = document.querySelector<HTMLButtonElement>('#theme')!;
const root = document.documentElement;
theme.setAttribute('aria-pressed', String(root.classList.contains('light')));
theme.onclick = () => {
  const light = root.classList.toggle('light');
  theme.setAttribute('aria-pressed', String(light));
  try {
    localStorage.setItem('theme', light ? 'light' : 'dark');
  } catch {}
};

const menu = document.querySelector<HTMLButtonElement>('#nav-button')!;
const nav = document.querySelector('nav')!;
function showMenu(open: boolean) {
  menu.setAttribute('aria-expanded', String(open));
  nav.classList.toggle('open', open);
}
menu.onclick = () => showMenu(!nav.classList.contains('open'));
document.addEventListener('click', (event) => {
  if (!menu.contains(event.target as Node)) showMenu(false);
});
document.addEventListener('keydown', (event) => {
  if (event.key === 'Escape' && nav.classList.contains('open')) {
    showMenu(false);
    menu.focus();
  }
});

const player = document.querySelector('video')!;
const chapters = document.querySelectorAll<HTMLButtonElement>('.chapters button');
const captions = document.querySelectorAll<HTMLParagraphElement>('#caption p');
function playScene(index: number) {
  const chapter = chapters[index];
  chapters.forEach((button, i) => {
    button.setAttribute('aria-pressed', String(index === i));
    captions[i].hidden = index !== i;
  });
  player.setAttribute('aria-label', chapter.textContent!.trim());
  if (player.getAttribute('src') !== chapter.dataset.src) {
    player.removeAttribute('poster');
    player.src = chapter.dataset.src!;
  } else {
    player.currentTime = 0;
  }
  player.play().catch(() => {
    /* Native playback controls remain available. */
  });
}
chapters.forEach((button, index) => (button.onclick = () => playScene(index)));
document.querySelectorAll<HTMLAnchorElement>('[data-watch]').forEach((link) => {
  link.onclick = () => playScene(0);
});
new IntersectionObserver(([entry]) => {
  if (!entry.isIntersecting) player.pause();
}).observe(player);
