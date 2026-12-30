using System.Reflection;
using Wpf.Ui.Controls;

namespace DeskPortals
{
    public partial class AboutWindow : FluentWindow
    {
        public AboutWindow()
        {
            InitializeComponent();
            DeskPortals.Util.Theme.ApplyFluent(this);
            var v = Assembly.GetExecutingAssembly().GetName().Version;
            VersionTextBlock.Text = $"Version {v.Major}.{v.Minor}.{v.Build}";
        }

    }
}