using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace TextureSwapper.Core.Models
{
    public class DecalOverlay : INotifyPropertyChanged
    {
        public string ImagePath
        {
            get;
            set => SetProperty(ref field, value);
        } = string.Empty;
        public double X
        {
            get;
            set => SetProperty(ref field, value);
        }
        public double Y
        {
            get;
            set => SetProperty(ref field, value);
        }
        public double Scale
        {
            get;
            set => SetProperty(ref field, value);
        } = 1.0;
        public double Rotation
        {
            get;
            set => SetProperty(ref field, value);
        }
        public double Opacity
        {
            get;
            set => SetProperty(ref field, value);
        } = 1.0;
        public double Brightness
        {
            get;
            set => SetProperty(ref field, value);
        }
        public double Contrast
        {
            get;
            set => SetProperty(ref field, value);
        } = 1.0;
        public DecalBlendMode BlendMode
        {
            get;
            set => SetProperty(ref field, value);
        } = DecalBlendMode.Normal;

        public event PropertyChangedEventHandler? PropertyChanged;

        protected void SetProperty<T>(
            ref T field,
            T value,
            [CallerMemberName] string? propertyName = null
        )
        {
            if (!EqualityComparer<T>.Default.Equals(field, value))
            {
                field = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
            }
        }
    }

    public enum DecalBlendMode
    {
        Normal,
        Multiply,
        Screen,
        Overlay,
    }
}
