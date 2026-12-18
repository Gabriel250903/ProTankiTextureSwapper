using System.Windows;
using System.Windows.Controls;
using TextureSwapper.ViewModels.Tabs;

namespace TextureSwapper.Views.Controls
{
    public partial class PaintsTabContent : UserControl
    {
        public PaintsTabContent()
        {
            InitializeComponent();
        }

        private void OnToggleFoldersClick(object sender, RoutedEventArgs e)
        {
            if (DataContext is PaintsTabViewModel vm)
            {
                vm.IsFoldersPaneVisible = !vm.IsFoldersPaneVisible;
            }
        }

        private void OnInGamePaintsSizeChanged(object sender, SizeChangedEventArgs e)
        {
            if (e.WidthChanged && DataContext is PaintsTabViewModel vm)
            {
                double width = e.NewSize.Width;
                int cols = (int)((width - 20) / 230);
                if (cols < 1)
                {
                    cols = 1;
                }
                if (cols > 6)
                {
                    cols = 6;
                }
                vm.UpdateInGamePaintColumns(cols);
            }
        }

        private void OnListSizeChanged(object sender, SizeChangedEventArgs e)
        {
            if (e.WidthChanged && DataContext is PaintsTabViewModel vm)
            {
                double width = e.NewSize.Width;
                int cols = (int)((width - 25) / 230);
                if (cols < 1)
                {
                    cols = 1;
                }
                if (cols > 4)
                {
                    cols = 4;
                }
                vm.UpdateColumns(cols);
            }
        }
    }
}
