using System.ComponentModel.DataAnnotations;

namespace TodoReport.Api.Contracts;

public record TeamDto(int Id, string Name, string? Description, int? LeadId, string? LeadName, bool IsActive,
    int MemberCount, int OpenTasks, int CompletedTasks, int OverdueTasks, DateTime CreatedAt);

public record TeamMemberDto(int Id, string UserName, string Name, string Email, string RoleName, string Status,
    int OpenTasks, int CompletedTasks, int OverdueTasks);

public record TeamDetailDto(TeamDto Team, IReadOnlyList<TeamMemberDto> Members);

public class TeamRequest
{
    [Required, StringLength(100, MinimumLength = 2)] public string Name { get; set; } = "";
    [StringLength(500)] public string? Description { get; set; }
    public int? LeadId { get; set; }
    public bool IsActive { get; set; } = true;
}

public class TeamMembersRequest
{
    public List<int> UserIds { get; set; } = new();
}

public record RoleDto(int Id, string Name, string? Description, bool IsSystem, int UserCount,
    Dictionary<string, string[]> Permissions);

public class RoleRequest
{
    [Required, StringLength(100, MinimumLength = 2)] public string Name { get; set; } = "";
    [StringLength(500)] public string? Description { get; set; }
    public Dictionary<string, string[]> Permissions { get; set; } = new();
}

public record ModuleDto(string Key, string Name, string[] Actions);
