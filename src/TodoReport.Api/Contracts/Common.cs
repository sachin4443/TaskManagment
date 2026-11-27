using TodoReport.Api.Domain;

namespace TodoReport.Api.Contracts;

public record PagedResult<T>(IReadOnlyList<T> Items, int Total, int Page, int PageSize);

public record IdName(int Id, string Name);

public static class PermissionMapper
{
    public static readonly PermissionAction[] Actions =
    {
        PermissionAction.View, PermissionAction.Add, PermissionAction.Edit, PermissionAction.Delete,
        PermissionAction.Approve, PermissionAction.Export, PermissionAction.Assign
    };

    public static string[] ToNames(PermissionAction a) =>
        Actions.Where(x => (a & x) == x).Select(x => x.ToString()).ToArray();

    public static PermissionAction FromNames(IEnumerable<string>? names)
    {
        var result = PermissionAction.None;
        foreach (var n in names ?? Enumerable.Empty<string>())
            if (Enum.TryParse<PermissionAction>(n, true, out var a) && Actions.Contains(a)) result |= a;
        return result;
    }

    public static Dictionary<string, string[]> ToDictionary(IEnumerable<(string Module, PermissionAction Actions)> perms) =>
        perms.Where(p => p.Actions != PermissionAction.None)
            .GroupBy(p => p.Module)
            .ToDictionary(g => g.Key, g => ToNames(g.Aggregate(PermissionAction.None, (acc, p) => acc | p.Actions)));
}
