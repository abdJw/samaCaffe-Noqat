using System;

namespace SkyLoyalty.Domain;

public sealed record Customer(
    string Id,
    string Code,
    string Name,
    string Mobile,
    DateTimeOffset JoinedAt,
    string? ReferredBy,
    Tier Tier,
    bool Active);
