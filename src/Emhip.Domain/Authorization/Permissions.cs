namespace Emhip.Domain.Authorization;

/// <summary>
/// The full catalog of granular permissions. Stored as claims on ApplicationRole
/// (ClaimType = PermissionClaimType) and flattened onto each user's JWT at login — see
/// Emhip.Api.Auth.TokenService. Enforced via a per-permission authorization policy
/// registered in Program.cs (`AddPolicy(permission, ...)`), applied to controllers with
/// `[Authorize(Policy = Permissions.Guests.View)]`.
/// </summary>
public static class Permissions
{
    public const string ClaimType = "permission";

    public static class Dashboard
    {
        public const string ViewCmhw = "dashboard.cmhw.view";
        public const string ViewHubManager = "dashboard.hubmanager.view";
    }

    public static class Guests
    {
        public const string View = "guests.view";
        public const string Register = "guests.register";
        public const string Edit = "guests.edit";
        public const string DemographicsView = "guests.demographics.view";
        public const string DemographicsEdit = "guests.demographics.edit";
        public const string ClinicalView = "guests.clinical.view";
        public const string ClinicalEdit = "guests.clinical.edit";
        public const string PathwayView = "guests.pathway.view";
        public const string PathwayEdit = "guests.pathway.edit";
        public const string NotesView = "guests.notes.view";
        public const string NotesAdd = "guests.notes.add";
        public const string ContactsAdd = "guests.contacts.add";
        /// <summary>
        /// May log a contact as a CPN contact (the "Is this a CPN contact?" toggle on the Add
        /// Contact popup, the CPN follow-up session and the Part 1 initial assessment). Granted to
        /// the CPN role by default; an admin can add it to any other role.
        /// </summary>
        public const string CpnContactsLog = "guests.contacts.cpn";
        /// <summary>See who accessed or changed a guest's record (the per-guest access log — UK GDPR accountability).</summary>
        public const string AuditView = "guests.audit.view";
        /// <summary>Download a guest's complete record (subject access request bundle). Every export is logged.</summary>
        public const string Export = "guests.export";
        /// <summary>Irreversibly anonymise a guest's record (right to erasure / end of retention).</summary>
        public const string Erase = "guests.erase";
        /// <summary>The INFORM review page: merge duplicates and place records that name no client. Includes safeguarding records.</summary>
        public const string MigrationReview = "guests.migration.review";
    }

    public static class FollowUps
    {
        public const string View = "followups.view";
        public const string Manage = "followups.manage";
    }

    public static class UrgentCases
    {
        public const string View = "urgentcases.view";
    }

    public static class Mdt
    {
        /// <summary>The Hub Manager's MDT queue: confirm CPN referrals, decline with reason, mark discussions as done.</summary>
        public const string Manage = "mdt.manage";
    }

    public static class Reports
    {
        public const string View = "reports.view";
        public const string Export = "reports.export";
    }

    public static class Documents
    {
        public const string View = "documents.view";
        public const string Upload = "documents.upload";
        public const string Edit = "documents.edit";
        public const string Delete = "documents.delete";
        public const string Restore = "documents.restore";
        /// <summary>Permanent deletion including the stored file — deliberately separate from soft delete.</summary>
        public const string Purge = "documents.purge";
    }

    public static class Settings
    {
        public const string View = "settings.view";
        public const string Manage = "settings.manage";
        public const string ManageLookups = "settings.lookups.manage";
    }

    public static class Admin
    {
        public const string ManageUsers = "admin.manageusers";
        public const string ManageRoles = "admin.manageroles";
    }

    /// <summary>Every permission in the catalog — used to register authorization policies and to render the admin role-editor UI.</summary>
    public static readonly IReadOnlyList<string> All =
    [
        Dashboard.ViewCmhw, Dashboard.ViewHubManager,
        Guests.View, Guests.Register, Guests.Edit, Guests.DemographicsView, Guests.DemographicsEdit,
        Guests.ClinicalView, Guests.ClinicalEdit, Guests.PathwayView, Guests.PathwayEdit,
        Guests.NotesView, Guests.NotesAdd, Guests.ContactsAdd, Guests.CpnContactsLog,
        Guests.AuditView, Guests.Export, Guests.Erase, Guests.MigrationReview,
        FollowUps.View, FollowUps.Manage,
        UrgentCases.View,
        Mdt.Manage,
        Reports.View, Reports.Export,
        Documents.View, Documents.Upload, Documents.Edit, Documents.Delete, Documents.Restore, Documents.Purge,
        Settings.View, Settings.Manage, Settings.ManageLookups,
        Admin.ManageUsers, Admin.ManageRoles,
    ];

    /// <summary>Grouped view of <see cref="All"/> for the admin role-editor UI (group label -> permission names).</summary>
    public static readonly IReadOnlyDictionary<string, string[]> Groups = new Dictionary<string, string[]>
    {
        ["Dashboard"] = [Dashboard.ViewCmhw, Dashboard.ViewHubManager],
        ["Guests"] =
        [
            Guests.View, Guests.Register, Guests.Edit, Guests.DemographicsView, Guests.DemographicsEdit,
            Guests.ClinicalView, Guests.ClinicalEdit, Guests.PathwayView, Guests.PathwayEdit,
            Guests.NotesView, Guests.NotesAdd, Guests.ContactsAdd, Guests.CpnContactsLog,
            Guests.AuditView, Guests.Export, Guests.Erase, Guests.MigrationReview,
        ],
        ["Scheduled contacts"] = [FollowUps.View, FollowUps.Manage],
        ["Urgent Cases"] = [UrgentCases.View],
        ["MDT"] = [Mdt.Manage],
        ["Reports"] = [Reports.View, Reports.Export],
        ["Documents"] = [Documents.View, Documents.Upload, Documents.Edit, Documents.Delete, Documents.Restore, Documents.Purge],
        ["Settings"] = [Settings.View, Settings.Manage, Settings.ManageLookups],
        ["Administration"] = [Admin.ManageUsers, Admin.ManageRoles],
    };
}
