using System.Globalization;
using CompanyGuard.Domain;
using Microsoft.Data.Sqlite;

namespace CompanyGuard.Data;

/// <summary>
/// Seeds the permission catalog and the role-to-permission links from code. Idempotent, so a
/// restart repairs a partial seed. Runs after migrations, in its own transaction.
/// </summary>
public static class CatalogSeeder
{
    public static int Apply(SqliteConnectionFactory factory)
    {
        ArgumentNullException.ThrowIfNull(factory);
        using var connection = factory.Open();
        using var transaction = connection.BeginTransaction();
        var now = DateTimeOffset.UtcNow.ToString("O", CultureInfo.InvariantCulture);

        foreach (var code in Permissions.All)
        {
            using var insert = connection.CreateCommand();
            insert.Transaction = transaction;
            insert.CommandText =
                """
                INSERT INTO permission (id, code, description_fr) VALUES ($id, $code, $description)
                ON CONFLICT (code) DO UPDATE SET description_fr = excluded.description_fr;
                """;
            insert.Parameters.AddWithValue("$id", "perm-" + code.Replace('.', '-'));
            insert.Parameters.AddWithValue("$code", code);
            insert.Parameters.AddWithValue("$description", FrenchDescriptions.GetValueOrDefault(code, code));
            insert.ExecuteNonQuery();
        }

        foreach (var role in Roles.Defaults)
        {
            using (var upsertRole = connection.CreateCommand())
            {
                upsertRole.Transaction = transaction;
                upsertRole.CommandText =
                    """
                    INSERT INTO role (id, name, display_name_fr, is_system, created_at_utc)
                    VALUES ($id, $name, $display, $isSystem, $created)
                    ON CONFLICT (id) DO UPDATE SET display_name_fr = excluded.display_name_fr;
                    """;
                upsertRole.Parameters.AddWithValue("$id", role.Id);
                upsertRole.Parameters.AddWithValue("$name", role.Name);
                upsertRole.Parameters.AddWithValue("$display", role.DisplayNameFr);
                upsertRole.Parameters.AddWithValue("$isSystem", role.IsSystem ? 1 : 0);
                upsertRole.Parameters.AddWithValue("$created", now);
                upsertRole.ExecuteNonQuery();
            }

            using var clear = connection.CreateCommand();
            clear.Transaction = transaction;
            clear.CommandText = "DELETE FROM role_permission WHERE role_id = $role;";
            clear.Parameters.AddWithValue("$role", role.Id);
            clear.ExecuteNonQuery();

            foreach (var code in role.Permissions)
            {
                using var link = connection.CreateCommand();
                link.Transaction = transaction;
                link.CommandText =
                    """
                    INSERT INTO role_permission (role_id, permission_id)
                    SELECT $role, id FROM permission WHERE code = $code;
                    """;
                link.Parameters.AddWithValue("$role", role.Id);
                link.Parameters.AddWithValue("$code", code);
                link.ExecuteNonQuery();
            }
        }

        transaction.Commit();

        using var count = connection.CreateCommand();
        count.CommandText = "SELECT COUNT(*) FROM permission;";
        return Convert.ToInt32(count.ExecuteScalar(), CultureInfo.InvariantCulture);
    }

    private static readonly Dictionary<string, string> FrenchDescriptions = new(StringComparer.Ordinal)
    {
        [Permissions.ReminderRead] = "Consulter les rappels",
        [Permissions.ReminderCreate] = "Créer un rappel",
        [Permissions.ReminderUpdate] = "Modifier un rappel",
        [Permissions.ReminderDelete] = "Supprimer un rappel",
        [Permissions.TaskRead] = "Consulter les tâches",
        [Permissions.TaskCreate] = "Créer une tâche",
        [Permissions.TaskUpdate] = "Modifier une tâche",
        [Permissions.TaskDelete] = "Supprimer une tâche",
        [Permissions.ContractRead] = "Consulter les contrats",
        [Permissions.ContractCreate] = "Créer un contrat",
        [Permissions.ContractUpdate] = "Modifier un contrat",
        [Permissions.ContractDelete] = "Supprimer un contrat",
        [Permissions.DocumentRead] = "Consulter les documents",
        [Permissions.DocumentUpload] = "Envoyer un document",
        [Permissions.DocumentDelete] = "Supprimer un document",
        [Permissions.AssetRead] = "Consulter les véhicules et équipements",
        [Permissions.AssetManage] = "Gérer les véhicules et équipements",
        [Permissions.UserRead] = "Consulter les utilisateurs",
        [Permissions.UserManage] = "Gérer les utilisateurs",
        [Permissions.RoleManage] = "Gérer les rôles",
        [Permissions.DeviceRead] = "Consulter les appareils",
        [Permissions.DevicePairOwn] = "Associer son propre téléphone",
        [Permissions.DevicePairOther] = "Associer le téléphone d'un autre utilisateur",
        [Permissions.DeviceRevoke] = "Révoquer un appareil",
        [Permissions.BackupRun] = "Lancer une sauvegarde",
        [Permissions.BackupRead] = "Consulter les sauvegardes",
        [Permissions.BackupRestore] = "Restaurer une sauvegarde",
        [Permissions.AuditRead] = "Consulter le journal d'audit",
        [Permissions.SettingsWrite] = "Modifier les paramètres",
        [Permissions.SecurityManage] = "Gérer la sécurité du serveur",
        [Permissions.VehicleRead] = "Consulter les véhicules",
        [Permissions.VehicleManage] = "Gérer les véhicules",
        [Permissions.EmployeeRead] = "Consulter les employés",
        [Permissions.EmployeeManage] = "Gérer les employés",
        [Permissions.EmployeeList] = "Lister les employés",
        [Permissions.EmployeeSearch] = "Rechercher les employés",
        [Permissions.EmployeeDeactivate] = "Désactiver un employé",
        [Permissions.EmployeeReactivate] = "Réactiver un employé",
    };
}
