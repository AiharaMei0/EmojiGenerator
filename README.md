# 表情包生成器

一个 Windows 桌面工具，把文字排进图片素材的对话气泡，再复制整张图片。

## 使用

1. 双击 `Start-EmojiGenerator.cmd`。首次启动会用 Windows 自带的 .NET Framework 编译。已编译时也可以直接打开 `dist\EmojiGenerator.exe`。
2. 选择「蕾姆 · 开心」或「蕾姆 · 难过」，再选择楷体、宋体或黑体。
3. 输入文字并查看预览。应用按气泡区域自动换行、缩放字号并居中，Enter 可保留你指定的换行。文字放不下时，缩短内容或减少手动换行。
4. 点击「生成并复制」或按 Ctrl+Enter，再到支持粘贴图片的应用中按 Ctrl+V。

## 添加素材和字体

- 「添加素材」支持 PNG、JPG、JPEG 和 BMP。在导入窗口选择椭圆或矩形，拖框标出气泡内部，再点击「保存素材」。
- 「添加字体」支持 TTF、TTC 和 Windows 能加载的 OTF。导入后字体会出现在下拉列表中。楷体、宋体和黑体来自本机 Windows 字体。若某种预设字体在另一台电脑上缺失，可使用「添加字体」导入相应字体文件。
- 自定义素材和字体保存在 `%LOCALAPPDATA%\EmojiGenerator`，重启后会自动加载。PNG 剪贴板格式保留透明度，同时提供 Windows 位图格式供其他应用粘贴。

## 从源码构建

在项目目录运行 `powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\build.ps1`。若复制应用到其他位置，请一起复制整个 `dist` 目录。
