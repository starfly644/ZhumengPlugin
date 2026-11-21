using System.Windows;

namespace AutoCAD_CSharp_plug_in.Gallery.UI
{
    public partial class PromptDialog : Window
    {
        private PromptDialog(string title, string label, string value)
        {
            InitializeComponent();
            Title = title;
            LabelText.Text = label;
            InputBox.Text = value ?? "";
            Loaded += (s, e) => { InputBox.Focus(); InputBox.SelectAll(); };
        }

        /// <summary>取消时返回 null；输入为空时 allowEmpty 为 true 返回 ""，否则返回 null</summary>
        public static string Ask(string title, string label, string value = null, bool allowEmpty = false)
        {
            var dlg = new PromptDialog(title, label, value);
            if (!DialogHelper.ShowDialog(dlg)) return null;
            string text = dlg.InputBox.Text?.Trim() ?? "";
            return text.Length == 0 && !allowEmpty ? null : text;
        }

        private void OnOk(object sender, RoutedEventArgs e) => DialogResult = true;
    }
}
