using System.Text.Json;
using Mogri.Interfaces.ViewModels;
using Mogri.Models;
using Mogri.ViewModels;

namespace Mogri.Json;

internal static class MogriJsonSerializer
{
    public static JsonSerializerOptions Options { get; } = createOptions();

    private static JsonSerializerOptions createOptions()
    {
        var options = new JsonSerializerOptions
        {
            WriteIndented = false
        };

        options.Converters.Add(new ColorJsonConverter());
        options.Converters.Add(new InterfaceConverter<IModelViewModel, ModelViewModel>());
        options.Converters.Add(new InterfaceListConverter<ILoraViewModel, LoraViewModel>());

        return options;
    }
}
