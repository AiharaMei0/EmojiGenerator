const host = 'local.emojigenerator.browser';
const root = 'generate-emoji';
const defaults = {
  templates: [
    {id: 'Rem_happy', title: '蕾姆·开心'},
    {id: 'Rem_sad', title: '蕾姆·难过'},
  ],
  fonts: [
    {id: 'KaiTi', title: '楷体'},
    {id: 'SimSun', title: '宋体'},
    {id: 'SimHei', title: '黑体'},
  ],
};

function addMenu(id, title, parentId) {
  const options = {id, title, contexts: ['selection']};
  if (parentId) options.parentId = parentId;
  return new Promise((resolve, reject) => {
    chrome.contextMenus.create(options, () => {
      if (chrome.runtime.lastError) reject(new Error(chrome.runtime.lastError.message));
      else resolve();
    });
  });
}

async function replaceMenu({templates, fonts}) {
  await chrome.contextMenus.removeAll();
  await addMenu(root, '生成表情');
  for (const template of templates) {
    const item = 'template:' + template.id;
    await addMenu(item, template.title, root);
    for (const font of fonts) {
      await addMenu(JSON.stringify([template.id, font.id]), font.title, item);
    }
  }
}

async function report(message, badge, error = false) {
  await chrome.storage.local.set({status: message});
  await chrome.action.setBadgeBackgroundColor({color: error ? '#a53728' : '#21654b'});
  await chrome.action.setBadgeText({text: badge});
}

async function sendToApp(request) {
  let reply;
  try {
    reply = await chrome.runtime.sendNativeMessage(host, request);
  } catch {
    throw new Error('未能连接本机程序。请在表情包生成器中点击「浏览器右键」完成设置。');
  }
  if (!reply?.ok) throw new Error(reply?.error || '本机程序未能生成图片。');
  return reply;
}

let refresh = Promise.resolve();
function refreshMenu(firstLoad = false) {
  refresh = refresh.catch(console.error).then(async () => {
    try {
      const catalog = await sendToApp({action: 'catalog'});
      await replaceMenu(catalog);
      await report('菜单已更新。选中文字后即可右键生成。', '');
    } catch (error) {
      if (firstLoad) await replaceMenu(defaults);
      await report(error.message, '!', true);
    }
  });
  return refresh;
}

chrome.runtime.onInstalled.addListener(() => { refreshMenu(true).catch(console.error); });
chrome.runtime.onStartup.addListener(() => { refreshMenu().catch(console.error); });

chrome.runtime.onMessage.addListener((request, sender, respond) => {
  if (request.action !== 'refresh') return false;
  refreshMenu().then(() => respond({}), () => respond({}));
  return true;
});

async function generate(info) {
  if (typeof info.menuItemId !== 'string' || !info.menuItemId.startsWith('[')) return;
  const [template, font] = JSON.parse(info.menuItemId);
  try {
    await sendToApp({action: 'generate', template, font, text: info.selectionText || ''});
    await report('图片已复制到 Windows 剪贴板，可以按 Ctrl+V 粘贴。', '✓');
  } catch (error) {
    await report(error.message, '!', true);
  }
}

chrome.contextMenus.onClicked.addListener(info => { generate(info).catch(console.error); });
