using System.Reactive;
using System.Reactive.Linq;

namespace PurpleExplorer.Services;

/// <summary>
/// Suspension driver for demo mode: always starts from a default <see cref="AppState"/> and never writes to disk,
/// so the demo shows the default settings and leaves the user's saved state untouched.
/// </summary>
public class TransientSuspensionDriver : ISuspensionDriver
{
    public IObservable<object> LoadState() => Observable.Return<object>(new AppState());

    public IObservable<Unit> SaveState(object state) => Observable.Return(Unit.Default);

    public IObservable<Unit> InvalidateState() => Observable.Return(Unit.Default);
}
