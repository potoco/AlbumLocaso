document.addEventListener('DOMContentLoaded', () => {
  const progressDialog = document.getElementById('import-progress-dialog');
  const resultDialog = document.getElementById('import-result-dialog');
  const importForms = Array.from(document.querySelectorAll('.folder-import-form'));
  let submittingImport = false;

  progressDialog?.addEventListener('cancel', event => event.preventDefault());
  for (const form of importForms) {
    form.addEventListener('submit', event => {
      if (submittingImport || !progressDialog?.showModal) {
        if (submittingImport) event.preventDefault();
        return;
      }

      event.preventDefault();
      submittingImport = true;
      document.getElementById('import-folder-name').textContent = form.dataset.folderName || '';
      progressDialog.showModal();
      document.querySelectorAll('.folder-import-button').forEach(button => { button.disabled = true; });
      window.setTimeout(() => HTMLFormElement.prototype.submit.call(form), 80);
    });
  }

  if (resultDialog?.showModal) resultDialog.showModal();
  window.addEventListener('pageshow', event => {
    if (!event.persisted) return;
    submittingImport = false;
    if (progressDialog?.open) progressDialog.close();
    document.querySelectorAll('.folder-import-button').forEach(button => { button.disabled = false; });
  });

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
