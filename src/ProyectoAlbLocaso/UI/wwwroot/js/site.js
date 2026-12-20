document.addEventListener('DOMContentLoaded', () => {
  const search = document.getElementById('file-search');
  if (!search) return;
  const items = Array.from(document.querySelectorAll('[data-search-name]'));
  const empty = document.getElementById('search-empty');
  search.addEventListener('input', () => {
    const query = search.value.trim().toLocaleLowerCase();
    let visible = 0;
    for (const item of items) {
      const matches = (item.dataset.searchName || '').toLocaleLowerCase().includes(query);
      item.hidden = !matches;
      if (matches) visible++;
    }
    if (empty) empty.hidden = !query || visible > 0;
  });
});
