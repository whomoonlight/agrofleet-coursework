using System.Text.Json;

namespace AgroFleet.Contracts;

public sealed record Operation(Guid Id, long ExpectedRevision, string Kind, JsonElement Body, DateOnly Day);
public sealed record Receipt(Guid Id, long Revision);
public sealed record SyncConflict(long ServerRevision, string Message);
public sealed record SignIn(string User, string Password);
public sealed record Session(string Token, string Role, DateTimeOffset Expires);

public sealed record RowChange(Guid Id, JsonElement? Row);
public sealed record FleetDelta(long From, long Through, Dictionary<string, RowChange[]> Tables);
