const statusLine = document.querySelector('#status');
const refreshButton = document.querySelector('#refresh');

async function updateStatus() {
  const {status} = await chrome.storage.local.get('status');
  if (status) statusLine.textContent = status;
}

updateStatus().catch(console.error);
chrome.storage.onChanged.addListener((changes, area) => {
  if (area === 'local' && changes.status?.newValue) statusLine.textContent = changes.status.newValue;
});

refreshButton.addEventListener('click', async () => {
  refreshButton.disabled = true;
  statusLine.textContent = '正在更新菜单…';
  try {
    await chrome.runtime.sendMessage({action: 'refresh'});
    await updateStatus();
  } catch {
    statusLine.textContent = '刷新失败。请重新打开扩展后再试。';
  } finally {
    refreshButton.disabled = false;
  }
});
