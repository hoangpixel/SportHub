namespace SportHub.API.Helpers
{
    public static class Permissions
    {
        // USER / ADMIN USER MANAGEMENT
        public const string ViewUsers = "VIEW_USERS";
        public const string UpdateUserStatus = "UPDATE_USER_STATUS";
        public const string UpdateUserRoles = "UPDATE_USER_ROLES";

        // SPORT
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

        // TEAM / TOURNAMENT
        public const string CreateTeam = "CREATE_TEAM";
        public const string RegisterTournament = "REGISTER_TOURNAMENT";
        public const string ManageTournaments = "MANAGE_TOURNAMENTS";

        // PAYMENT / REVIEW / VOUCHER
        public const string CreateReview = "CREATE_REVIEW";
        public const string ManageVouchers = "MANAGE_VOUCHERS";

        // DASHBOARD
        public const string ViewAdminDashboard = "VIEW_ADMIN_DASHBOARD";
        public const string ViewOwnerDashboard = "VIEW_OWNER_DASHBOARD";

        public static readonly string[] All =
        {
            ViewUsers,
            UpdateUserStatus,
            UpdateUserRoles,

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

            CreateReview,
            ManageVouchers,

            ViewAdminDashboard,
            ViewOwnerDashboard
        };
    }
}