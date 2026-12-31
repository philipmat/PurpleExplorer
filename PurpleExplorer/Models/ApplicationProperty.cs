using System.Runtime.Serialization;

namespace PurpleExplorer.Models;

public class ApplicationProperty : ReactiveObject
{
    [DataMember]
    public string Key
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = string.Empty;

    [DataMember]
    public string Value
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = string.Empty;
}
