using System;

namespace SkyLoyalty.Domain;

public sealed record PointEntry(
    DateTimeOffset Ts,
    string CustomerId,
    EntryType Type,
    int Points,
    decimal? Invoice,
    string Operator,
    string Note);
