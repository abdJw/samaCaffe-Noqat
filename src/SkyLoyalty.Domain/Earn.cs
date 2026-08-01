using System;
using System.Collections.Generic;

namespace SkyLoyalty.Domain;

public sealed record EarnRequest(
    string CustomerId,
    decimal? InvoiceAmount,
    DateTimeOffset At);

public sealed record EarnResult(
    IReadOnlyList<PointEntry> Entries,
    int TotalAwarded,
    string? BlockedReason);
