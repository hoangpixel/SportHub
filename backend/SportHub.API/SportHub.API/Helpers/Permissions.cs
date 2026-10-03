namespace SportHub.API.Helpers
{
    public static class Permissions
    {
        // USER / ADMIN USER MANAGEMENT
        public const string ViewUsers = "VIEW_USERS";
        public const string CreateUser = "CREATE_USER";
        public const string UpdateUser = "UPDATE_USER";
        public const string UpdateUserStatus = "UPDATE_USER_STATUS";
        public const string UpdateUserRoles = "UPDATE_USER_ROLES";
        public const string DeleteUser = "DELETE_USER";

        // ROLE & PERMISSION MANAGEMENT
        public const string ViewRoles = "VIEW_ROLES";
        public const string ManageRoles = "MANAGE_ROLES";
        public const string ViewPermissions = "VIEW_PERMISSIONS";
        public const string ManagePermissions = "MANAGE_PERMISSIONS";

        // SPORT
        public const string ViewSports = "VIEW_SPORTS";
        public const string CreateSport = "CREATE_SPORT";
        public const string UpdateSport = "UPDATE_SPORT";
        public const string DeleteSport = "DELETE_SPORT";

        // VENUE / COURT
        public const string CreateVenue = "CREATE_VENUE";
        public const string UpdateOwnVenue = "UPDATE_OWN_VENUE";
        public const string ManageOwnCourts = "MANAGE_OWN_COURTS";

        // BOOKING
        public const string CreateBooking = "CREATE_BOOKING";
        public const string ViewOwnBookings = "VIEW_OWN_BOOKINGS";
        public const string ViewOwnerBookings = "VIEW_OWNER_BOOKINGS";

        // TEAM / TOURNAMENT / MATCH
        public const string CreateTeam = "CREATE_TEAM";
        public const string RegisterTournament = "REGISTER_TOURNAMENT";
        public const string ManageTournaments = "MANAGE_TOURNAMENTS";
        public const string RecordMatchResult = "RECORD_MATCH_RESULT";

        // PAYMENT / REVIEW / VOUCHER
        public const string CreateReview = "CREATE_REVIEW";
        public const string ManageVouchers = "MANAGE_VOUCHERS";

        // SUPPORT CHAT
        public const string ManageSupport = "MANAGE_SUPPORT";
        public const string ReplySupport = "REPLY_SUPPORT";

        // DASHBOARD
        public const string ViewAdminDashboard = "VIEW_ADMIN_DASHBOARD";
        public const string ViewOwnerDashboard = "VIEW_OWNER_DASHBOARD";

        public static readonly string[] All =
        {
            ViewUsers,
            CreateUser,
            UpdateUser,
            UpdateUserStatus,
            UpdateUserRoles,
            DeleteUser,

            ViewRoles,
            ManageRoles,
            ViewPermissions,
            ManagePermissions,

            ViewSports,
            CreateSport,
            UpdateSport,
            DeleteSport,

            CreateVenue,
            UpdateOwnVenue,
            ManageOwnCourts,

            CreateBooking,
            ViewOwnBookings,
            ViewOwnerBookings,

            CreateTeam,
            RegisterTournament,
            ManageTournaments,
            RecordMatchResult,

            CreateReview,
            ManageVouchers,

            ManageSupport,
            ReplySupport,

            ViewAdminDashboard,
            ViewOwnerDashboard
        };
    }
}