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
}
