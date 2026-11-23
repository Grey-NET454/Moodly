using Microsoft.Maui.Controls.Xaml;

namespace Moodly_2V.Services.Localization
{
    /// <summary>
    /// Разметка для XAML: Text="{loc:Tr greet_day}". Значение берётся из
    /// каталога Loc на момент разбора; при смене языка интерфейс перестраивается.
    /// </summary>
    [ContentProperty(nameof(Key))]
    public class TrExtension : IMarkupExtension<string>
    {
        public string Key { get; set; } = string.Empty;

        public string ProvideValue(IServiceProvider serviceProvider) => Loc.Tr(Key);

        object IMarkupExtension.ProvideValue(IServiceProvider serviceProvider)
            => ProvideValue(serviceProvider);
    }
}
