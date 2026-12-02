using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace EmojiGenerator
{
    internal static class AssetImport
    {
        internal static Template PickTemplate(IWin32Window owner, Library library)
        {
            using (var picker = new OpenFileDialog { Title = "选择图片素材", Filter = "图片文件|*.png;*.jpg;*.jpeg;*.bmp" })
            {
                if (picker.ShowDialog(owner) != DialogResult.OK) return null;
                try
                {
                    using (Bitmap image = Library.OpenImage(picker.FileName))
                    using (var dialog = new TemplateDialog(image, Path.GetFileNameWithoutExtension(picker.FileName)))
                    {
                        if (dialog.ShowDialog(owner) != DialogResult.OK) return null;
                        return library.AddTemplate(dialog.TemplateName, image, dialog.Bubble, dialog.Ellipse);
                    }
                }
                catch (Exception error)
                {
                    MessageBox.Show(owner, error.Message, "图片导入失败", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return null;
                }
            }
        }

        internal static Typeface PickFont(IWin32Window owner, Library library)
        {
            using (var picker = new OpenFileDialog { Title = "选择字体文件", Filter = "字体文件|*.ttf;*.ttc;*.otf" })
            {
                if (picker.ShowDialog(owner) != DialogResult.OK) return null;
                try { return library.AddFont(picker.FileName); }
                catch (Exception error)
                {
                    MessageBox.Show(owner, error.Message, "字体导入失败", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return null;
                }
            }
        }
    }
}
