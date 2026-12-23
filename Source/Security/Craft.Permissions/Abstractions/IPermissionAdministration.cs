using Craft.Core.Results;

namespace Craft.Permissions;

public sealed record RoleDefinition(Guid Id, string Code, string Name, PermissionScope Scope,
    bool IsCustom, bool Delegable, IReadOnlyList<string> Permissions);

public sealed record RoleInput(string Code, string Name, IReadOnlyList<string> Permissions);

public sealed record RoleUpdate(string Name, IReadOnlyList<string> Permissions);

public sealed record RoleClone(Guid SourceRoleId, string Code, string Name);

public interface IPermissionAdministration<TUserKey> where TUserKey : notnull
{
    Task<Result<IReadOnlyList<RoleDefinition>>> ListRolesAsync(CancellationToken cancellationToken = default);

    Task<Result<Guid>> CreateRoleAsync(RoleInput input, CancellationToken cancellationToken = default);

    Task<Result<Guid>> CloneRoleAsync(RoleClone input, CancellationToken cancellationToken = default);

    Task<Result> UpdateRoleAsync(Guid roleId, RoleUpdate input, CancellationToken cancellationToken = default);

    Task<Result> DeactivateRoleAsync(Guid roleId, CancellationToken cancellationToken = default);

    Task<Result> AssignRoleAsync(TUserKey userId, Guid roleId, CancellationToken cancellationToken = default);

    Task<Result> RevokeRoleAsync(TUserKey userId, Guid roleId, CancellationToken cancellationToken = default);

    Task<Result<IReadOnlyList<Guid>>> ListUserRolesAsync(TUserKey userId, CancellationToken cancellationToken = default);
}
