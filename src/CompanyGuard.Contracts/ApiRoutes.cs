namespace CompanyGuard.Contracts;

public static class ApiRoutes
{
    public const string Prefix = "/api/v1";

    public static class Auth
    {
        public const string Login = Prefix + "/auth/login";
        public const string Refresh = Prefix + "/auth/refresh";
        public const string Logout = Prefix + "/auth/logout";
        public const string Me = Prefix + "/auth/me";
        public const string UnlockHello = Prefix + "/auth/unlock/hello";
        public const string ResetCodeUse = Prefix + "/auth/reset-code/use";
    }

    public static class Pairing
    {
        public const string Create = Prefix + "/pairing/keys";
        public const string Redeem = Prefix + "/pairing/redeem";
    }

    public static class Devices
    {
        public const string List = Prefix + "/devices";
        public static string Revoke(string id) => Prefix + "/devices/" + id;
        public static string Wipe(string id) => Prefix + "/devices/" + id + "/wipe";
    }

    public static class Notifications
    {
        public const string List = Prefix + "/notifications";
        public const string Ack = Prefix + "/notifications/ack";
    }

    public static class Reminders
    {
        public const string List = Prefix + "/reminders";
        public const string Create = Prefix + "/reminders";
        public static string Get(string id) => Prefix + "/reminders/" + id;
        public static string Update(string id) => Prefix + "/reminders/" + id;
        public static string Delete(string id) => Prefix + "/reminders/" + id;
        public static string Complete(string id) => Prefix + "/reminders/" + id + "/complete";
        public static string Snooze(string id) => Prefix + "/reminders/" + id + "/snooze";
        public static string Postpone(string id) => Prefix + "/reminders/" + id + "/postpone";
        public const string Occurrences = Prefix + "/occurrences";
    }

    public static class Calendar
    {
        public const string Query = Prefix + "/calendar";
    }

    public static class Contracts
    {
        public const string List = Prefix + "/contracts";
        public const string Create = Prefix + "/contracts";
        public static string Get(string id) => Prefix + "/contracts/" + id;
        public static string Update(string id) => Prefix + "/contracts/" + id;
        public static string Delete(string id) => Prefix + "/contracts/" + id;
        public static string Renew(string id) => Prefix + "/contracts/" + id + "/renew";
    }

    public static class Documents
    {
        public const string List = Prefix + "/documents";
        public const string Create = Prefix + "/documents";
        public static string Get(string id) => Prefix + "/documents/" + id;
        public static string Update(string id) => Prefix + "/documents/" + id;
        public static string Delete(string id) => Prefix + "/documents/" + id;
        public static string Restore(string id) => Prefix + "/documents/" + id + "/restore";
        public static string Versions(string id) => Prefix + "/documents/" + id + "/versions";
        public static string Blob(string id) => Prefix + "/documents/" + id + "/blob";
    }

    public static class Tasks
    {
        public const string List = Prefix + "/tasks";
        public const string Create = Prefix + "/tasks";
        public static string Get(string id) => Prefix + "/tasks/" + id;
        public static string Update(string id) => Prefix + "/tasks/" + id;
        public static string Delete(string id) => Prefix + "/tasks/" + id;
        public static string Complete(string id) => Prefix + "/tasks/" + id + "/complete";
        public static string Reassign(string id) => Prefix + "/tasks/" + id + "/reassign";
    }

    public static class Assets
    {
        public const string List = Prefix + "/assets";
        public const string Create = Prefix + "/assets";
        public static string Get(string id) => Prefix + "/assets/" + id;
        public static string Update(string id) => Prefix + "/assets/" + id;
        public static string Delete(string id) => Prefix + "/assets/" + id;
        public static string Maintenance(string id) => Prefix + "/assets/" + id + "/maintenance";
    }

    public static class Search
    {
        public const string Query = Prefix + "/search";
    }

    public static class Backup
    {
        public const string Run = Prefix + "/backup/run";
        public const string List = Prefix + "/backup/list";
        public const string Verify = Prefix + "/backup/verify";
        public const string Restore = Prefix + "/backup/restore";
        public const string Prune = Prefix + "/backup/prune";
    }

    public static class Sync
    {
        public const string Pull = Prefix + "/sync/pull";
        public const string Push = Prefix + "/sync/push";
    }

    public static class Employees
    {
        public const string List = Prefix + "/employees";
        public const string Create = Prefix + "/employees";
        public static string Get(string id) => Prefix + "/employees/" + id;
        public static string Update(string id) => Prefix + "/employees/" + id;
        public static string Deactivate(string id) => Prefix + "/employees/" + id + "/deactivate";
        public static string Reactivate(string id) => Prefix + "/employees/" + id + "/reactivate";
        public static string Delete(string id) => Prefix + "/employees/" + id;
        public static string Search() => Prefix + "/employees/search";
    }

    public static class Vehicles
    {
        public const string List = Prefix + "/vehicles";
        public const string Create = Prefix + "/vehicles";
        public static string Get(string id) => Prefix + "/vehicles/" + id;
        public static string Update(string id) => Prefix + "/vehicles/" + id;
        public static string Delete(string id) => Prefix + "/vehicles/" + id;
        public static string Maintenance(string id) => Prefix + "/vehicles/" + id + "/maintenance";
    }
}
