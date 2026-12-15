using System.Collections;
using System.Windows;
using System.Windows.Controls;

namespace TextureSwapper.Views.Controls
{
    public partial class ShotPreviewStageControl : UserControl
    {
        public static readonly DependencyProperty ComponentOptionsProperty =
            DependencyProperty.Register(
                nameof(ComponentOptions),
                typeof(IEnumerable),
                typeof(ShotPreviewStageControl),
                new PropertyMetadata(null)
            );

        public IEnumerable? ComponentOptions
        {
            get => (IEnumerable?)GetValue(ComponentOptionsProperty);
            set => SetValue(ComponentOptionsProperty, value);
        }

        public static readonly DependencyProperty SelectedComponentOptionProperty =
            DependencyProperty.Register(
                nameof(SelectedComponentOption),
                typeof(object),
                typeof(ShotPreviewStageControl),
                new FrameworkPropertyMetadata(
                    null,
                    FrameworkPropertyMetadataOptions.BindsTwoWayByDefault
                )
            );

        public object? SelectedComponentOption
        {
            get => GetValue(SelectedComponentOptionProperty);
            set => SetValue(SelectedComponentOptionProperty, value);
        }

        public static readonly DependencyProperty SubtitleTextProperty =
            DependencyProperty.Register(
                nameof(SubtitleText),
                typeof(string),
                typeof(ShotPreviewStageControl),
                new PropertyMetadata("Preview updates live as you adjust BSCH, Color Mode, and Effect Style.")
            );

        public string SubtitleText
        {
            get => (string)GetValue(SubtitleTextProperty);
            set => SetValue(SubtitleTextProperty, value);
        }

        public ShotPreviewStageControl()
        {
            InitializeComponent();
        }
    }
}
