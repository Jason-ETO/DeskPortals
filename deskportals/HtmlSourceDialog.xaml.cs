using DeskPortals.Core.Html;
using System.IO;
using System.Windows;

namespace DeskPortals
{
    /// <summary>Asks for the file or URL an HTML frame shows (tray "Add HTML frame", frame menu "Change file or URL...").</summary>
    public partial class HtmlSourceDialog : Window
    {
        /// <summary>What the user typed (stored as the frame's source).</summary>
        public string Source => SourceTextBox.Text.Trim();

        /// <summary>The page address for Source; set when OK closes the dialog.</summary>
        public string Uri { get; private set; } = "";

        public HtmlSourceDialog(string? source = null)
        {
            InitializeComponent();
            DeskPortals.Util.Theme.Apply(this);
            SourceTextBox.Text = source ?? "";
            Loaded += (_, _) =>
            {
                SourceTextBox.Focus();
                SourceTextBox.SelectAll();
            };
        }

        private void BrowseButton_Click(object sender, RoutedEventArgs e)
        {
            var dialog = new Microsoft.Win32.OpenFileDialog
            {
                Filter = "HTML files (*.html;*.htm;*.hta)|*.html;*.htm;*.hta|All files (*.*)|*.*",
            };
            try
            {
                string current = Source.Trim('"');
                if (File.Exists(current)) dialog.InitialDirectory = Path.GetDirectoryName(current);
            }
            catch
            {
            }
            if (dialog.ShowDialog(this) == true)
            {
                SourceTextBox.Text = dialog.FileName;
            }
        }

        private void OkButton_Click(object sender, RoutedEventArgs e)
        {
            string? uri = HtmlSource.ToUri(Source);
            if (uri == null)
            {
                ErrorText.Visibility = Visibility.Visible;
                SourceTextBox.Focus();
                return;
            }
            Uri = uri;
            DialogResult = true;
        }
    }
}
