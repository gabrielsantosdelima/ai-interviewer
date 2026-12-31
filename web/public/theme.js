// Runs before the first paint, so a chosen theme never flashes the other one. A file, not inline: the host's CSP.
try {
  const theme = localStorage.getItem('theme');
  if (theme === 'light' || theme === 'dark') document.documentElement.dataset.theme = theme;
} catch {
  // Storage is blocked: the system theme applies.
}
