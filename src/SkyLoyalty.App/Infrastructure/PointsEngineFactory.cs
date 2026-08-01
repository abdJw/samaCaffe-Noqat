using SkyLoyalty.Data;
using SkyLoyalty.Services;
using SkyLoyalty.Services.Engine;

namespace SkyLoyalty.App.Infrastructure;

/// <summary>
/// Builds a fresh <see cref="PointsEngine"/> over a store snapshot for each
/// operation, so the engine sees an up-to-date ledger without holding state.
/// </summary>
public sealed class PointsEngineFactory
{
    private readonly IJsonStore _store;

    public PointsEngineFactory(IJsonStore store)
    {
        _store = store;
    }

    public PointsEngine Create()
    {
        var ctx = new StoreBackedPointsContext(_store);
        return new PointsEngine(ctx);
    }
}
