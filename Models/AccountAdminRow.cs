namespace OnlineBookstore.Models;

public sealed record AccountAdminRow(string Id, string Email, bool IsAdministrator, long? CustomerId, bool IsCurrentAccount);
