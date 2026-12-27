using System.Windows.Markup;
using WBinding = System.Windows.Data.Binding;
using BMode = System.Windows.Data.BindingMode;

namespace Untypo.Desktop;

[MarkupExtensionReturnType(typeof(object))]
public sealed class TrExtension : MarkupExtension
{
    public string Key { get; }

    public TrExtension(string key) => Key = key;

    public override object ProvideValue(IServiceProvider serviceProvider)
    {
        var binding = new WBinding($"[{Key}]") { Source = LocBridge.Instance, Mode = BMode.OneWay };
        return binding.ProvideValue(serviceProvider);
    }
}
