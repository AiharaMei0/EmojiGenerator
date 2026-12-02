using System;
using System.IO;
using System.Windows.Forms;
using Microsoft.VisualBasic.ApplicationServices;

namespace EmojiGenerator
{
    internal sealed class Program : WindowsFormsApplicationBase
    {
        private static readonly string AssetDirectory = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "img");
        private static readonly string DataDirectory = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "EmojiGenerator");
        private Library library;

        private Program()
        {
            IsSingleInstance = true;
            EnableVisualStyles = true;
        }

        protected override void OnCreateMainForm()
        {
            library = new Library(AssetDirectory, DataDirectory);
            MainForm = new MainForm(library);
        }

        [STAThread]
        private static void Main(string[] args)
        {
            Application.SetCompatibleTextRenderingDefault(false);
            var app = new Program();
            try
            {
                app.Run(args);
            }
            catch (Exception error)
            {
                MessageBox.Show("启动失败。\n" + error.Message, "表情包生成器", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                if (app.library != null) app.library.Dispose();
            }
        }
    }
}
