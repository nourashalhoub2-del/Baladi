namespace Baladi.MunicipalityDesk.Security;

public static class RoleNames
{
    public const string Admin = "Admin";
    public const string Manager = "Manager";
    public const string Staff = "Staff";

    public static readonly string[] All = [Admin, Manager, Staff];

    public const string StaffAreaRoles = "Admin,Manager,Staff";
}