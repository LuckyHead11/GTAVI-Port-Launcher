// Theme follows the OS on load and the switch forgets nothing, so no storage is touched.
document.documentElement.dataset.theme =
  matchMedia('(prefers-color-scheme: light)').matches ? 'light' : 'dark';

document.addEventListener('DOMContentLoaded', () => {
  const root = document.documentElement;

  const button = document.getElementById('theme');
  if (button) {
    const paint = () => {
      const light = root.dataset.theme === 'light';
      button.textContent = light ? 'Dark' : 'Light';
      button.setAttribute('aria-label', light ? 'Switch to the dark theme' : 'Switch to the light theme');
    };
    paint();
    button.addEventListener('click', () => {
      root.dataset.theme = root.dataset.theme === 'light' ? 'dark' : 'light';
      paint();
    });
  }

  // The board sorts like the app's: click a heading, click again to reverse.
  const table = document.getElementById('board');
  if (!table || !table.tHead) return;

  const body = table.tBodies[0];
  const buttons = [...table.tHead.querySelectorAll('button[data-key]')];

  buttons.forEach((button) => {
    button.addEventListener('click', () => {
      const th = button.closest('th');
      const key = button.dataset.key;
      const direction = th.getAttribute('aria-sort') === 'descending' ? 'ascending' : 'descending';
      const compare = key === 'name'
        ? (a, b) => a.dataset.name.localeCompare(b.dataset.name)
        : (a, b) => Number(a.dataset[key]) - Number(b.dataset[key]);

      [...body.rows]
        .sort((a, b) => (direction === 'ascending' ? compare(a, b) : compare(b, a)))
        .forEach((row) => body.appendChild(row));

      buttons.forEach((other) => other.closest('th').setAttribute('aria-sort', 'none'));
      th.setAttribute('aria-sort', direction);
    });
  });
});
