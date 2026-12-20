namespace CompanyGuard.Domain;

/// <summary>
/// The four built-in roles of V1.2 §4. Roles are data: they live in the <c>role</c> table and
/// carry rows in <c>role_permission</c>. This class only names the defaults that the
/// <c>0001_core</c> migration seeds.
/// </summary>
public static class Roles
{
    public const string Administrator = "administrator";
    public const string Manager = "manager";
    public const string Staff = "staff";
    public const string ReadOnly = "read_only";

    public static IReadOnlyList<Role> Defaults { get; } =
    [
        new()
        {
            Id = "role-administrator",
            Name = Administrator,
            DisplayNameFr = "Propriétaire / Administrateur",
            IsSystem = true,
            Permissions = Permissions.All,
        },
        new()
        {
            Id = "role-manager",
            Name = Manager,
            DisplayNameFr = "Responsable",
            IsSystem = true,
            Permissions =
            [
                Permissions.ReminderRead, Permissions.ReminderCreate, Permissions.ReminderUpdate, Permissions.ReminderDelete,
                Permissions.TaskRead, Permissions.TaskCreate, Permissions.TaskUpdate, Permissions.TaskDelete,
                Permissions.ContractRead, Permissions.ContractCreate, Permissions.ContractUpdate,
                Permissions.DocumentRead, Permissions.DocumentUpload,
                Permissions.AssetRead, Permissions.AssetManage,
                Permissions.VehicleRead, Permissions.VehicleManage,
                Permissions.UserRead, Permissions.DeviceRead, Permissions.DevicePairOwn,
            ],
        },
        new()
        {
            Id = "role-staff",
            Name = Staff,
            DisplayNameFr = "Collaborateur",
            IsSystem = true,
            Permissions =
            [
                Permissions.ReminderRead, Permissions.ReminderUpdate,
                Permissions.TaskRead, Permissions.TaskUpdate,
                Permissions.ContractRead,
                Permissions.DocumentRead,
                Permissions.AssetRead, Permissions.VehicleRead,
                Permissions.DevicePairOwn,
            ],
        },
        new()
        {
            Id = "role-read-only",
            Name = ReadOnly,
            DisplayNameFr = "Lecture seule",
            IsSystem = true,
            Permissions =
            [
                Permissions.ReminderRead,
                Permissions.TaskRead,
                Permissions.ContractRead,
                Permissions.AssetRead, Permissions.VehicleRead,
            ],
        },
    ];
}
