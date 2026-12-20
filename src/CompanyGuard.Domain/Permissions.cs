namespace CompanyGuard.Domain;

/// <summary>
/// Permission codes. V1.2 §4: permissions are enumerated constants in code, and the server
/// checks every call. These strings are stored in the <c>permission</c> table and are stable API.
/// </summary>
public static class Permissions
{
    // Records
    public const string ReminderRead = "reminder.read";
    public const string ReminderCreate = "reminder.create";
    public const string ReminderUpdate = "reminder.update";
    public const string ReminderDelete = "reminder.delete";
    public const string TaskRead = "task.read";
    public const string TaskCreate = "task.create";
    public const string TaskUpdate = "task.update";
    public const string TaskDelete = "task.delete";
    public const string ContractRead = "contract.read";
    public const string ContractCreate = "contract.create";
    public const string ContractUpdate = "contract.update";
    public const string ContractDelete = "contract.delete";
    public const string DocumentRead = "document.read";
    public const string DocumentUpload = "document.upload";
    public const string DocumentDelete = "document.delete";
    public const string AssetRead = "asset.read";
    public const string AssetManage = "asset.manage";

    // Vehicle and equipment
    public const string VehicleRead = "vehicle.read";
    public const string VehicleManage = "vehicle.manage";

    // Administration
    public const string UserRead = "user.read";
    public const string UserManage = "user.manage";
    public const string RoleManage = "role.manage";
    public const string DeviceRead = "device.read";
    public const string DevicePairOwn = "device.pair.own";
    public const string DevicePairOther = "device.pair.other";
    public const string DeviceRevoke = "device.revoke";
    public const string BackupRun = "backup.run";
    public const string BackupRead = "backup.read";
    public const string BackupRestore = "backup.restore";
    public const string AuditRead = "audit.read";
    public const string SettingsWrite = "settings.write";
    public const string SecurityManage = "security.manage";

    // Employee management
    public const string EmployeeRead = "employee.read";
    public const string EmployeeManage = "employee.manage";
    public const string EmployeeList = "employee.list";
    public const string EmployeeSearch = "employee.search";
    public const string EmployeeDeactivate = "employee.deactivate";
    public const string EmployeeReactivate = "employee.reactivate";

    /// <summary>Every permission code known to this build.</summary>
    public static IReadOnlyList<string> All { get; } =
    [
        ReminderRead, ReminderCreate, ReminderUpdate, ReminderDelete,
        TaskRead, TaskCreate, TaskUpdate, TaskDelete,
        ContractRead, ContractCreate, ContractUpdate, ContractDelete,
        DocumentRead, DocumentUpload, DocumentDelete,
        AssetRead, AssetManage,
        VehicleRead, VehicleManage,
        UserRead, UserManage, RoleManage,
        DeviceRead, DevicePairOwn, DevicePairOther, DeviceRevoke,
        BackupRun, BackupRead, BackupRestore, AuditRead, SettingsWrite, SecurityManage,
        EmployeeRead, EmployeeManage, EmployeeList, EmployeeSearch, EmployeeDeactivate, EmployeeReactivate,
    ];

    /// <summary>Employee permissions, for use by role catalogs and administration helpers.</summary>
    public static IReadOnlyList<string> EmployeeAll { get; } =
    [
        EmployeeRead, EmployeeManage, EmployeeList, EmployeeSearch, EmployeeDeactivate, EmployeeReactivate,
    ];

    public static bool IsEmployeeManagement(string permission) =>
        permission is EmployeeRead or EmployeeManage or EmployeeList or EmployeeSearch or EmployeeDeactivate or EmployeeReactivate;

    public static bool IsVehicleManagement(string permission) =>
        permission is VehicleRead or VehicleManage;
}
