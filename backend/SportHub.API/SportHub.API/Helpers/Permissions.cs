namespace SportHub.API.Helpers
{
    public static class Permissions
    {
        // ==============================
        // DASHBOARD
        // ==============================
        public const string ViewAdminDashboard = "VIEW_ADMIN_DASHBOARD";
        public const string ViewOwnerDashboard = "VIEW_OWNER_DASHBOARD";

        // ==============================
        // USER
        // ==============================
        public const string ViewUsers = "VIEW_USERS";
        public const string CreateUser = "CREATE_USER";
        public const string UpdateUser = "UPDATE_USER";
        public const string DeleteUser = "DELETE_USER";
        public const string UpdateUserStatus = "UPDATE_USER_STATUS";
        public const string UpdateUserRoles = "UPDATE_USER_ROLES";

        // ==============================
        // ROLE / PERMISSION
        // ==============================
        public const string ViewRoles = "VIEW_ROLES";
        public const string ViewPermissions = "VIEW_PERMISSIONS";
        public const string ManageRolePermissions = "MANAGE_ROLE_PERMISSIONS";

        // ==============================
        // SPORT
        // ==============================
        public const string ViewSports = "VIEW_SPORTS";
        public const string CreateSport = "CREATE_SPORT";
        public const string UpdateSport = "UPDATE_SPORT";
        public const string DeleteSport = "DELETE_SPORT";

        // ==============================
        // VENUE
        // ==============================
        public const string ViewVenues = "VIEW_VENUES";
        public const string CreateVenue = "CREATE_VENUE";
        public const string UpdateOwnVenue = "UPDATE_OWN_VENUE";

        // ==============================
        // COURT
        // ==============================
        public const string ViewCourts = "VIEW_COURTS";
        public const string ManageOwnCourts = "MANAGE_OWN_COURTS";
        public const string OperateCourts = "OPERATE_COURTS";

        // ==============================
        // BOOKING
        // ==============================
        public const string CreateBooking = "CREATE_BOOKING";
        public const string ViewOwnBookings = "VIEW_OWN_BOOKINGS";
        public const string ViewOwnerBookings = "VIEW_OWNER_BOOKINGS";
        public const string ManageBookings = "MANAGE_BOOKINGS";
        public const string ManageOpenPlayParticipants = "MANAGE_OPEN_PLAY_PARTICIPANTS";

        // ==============================
        // PAYMENT
        // ==============================
        public const string ViewPayments = "VIEW_PAYMENTS";
        public const string RefundPayment = "REFUND_PAYMENT";

        // ==============================
        // VOUCHER
        // ==============================
        public const string ViewVouchers = "VIEW_VOUCHERS";
        public const string ManageVouchers = "MANAGE_VOUCHERS";

        // ==============================
        // REVIEW
        // ==============================
        public const string CreateReview = "CREATE_REVIEW";
        public const string ModerateReviews = "MODERATE_REVIEWS";

        // ==============================
        // TEAM
        // ==============================
        public const string ViewTeams = "VIEW_TEAMS";
        public const string CreateTeam = "CREATE_TEAM";
        public const string ManageTeams = "MANAGE_TEAMS";

        // ==============================
        // TOURNAMENT
        // ==============================
        public const string ViewTournaments = "VIEW_TOURNAMENTS";
        public const string RegisterTournament = "REGISTER_TOURNAMENT";
        public const string ManageTournaments = "MANAGE_TOURNAMENTS";
        public const string DeleteTournaments = "DELETE_TOURNAMENTS";

        // ==============================
        // MATCH
        // ==============================
        public const string ViewMatches = "VIEW_MATCHES";
        public const string ManageMatches = "MANAGE_MATCHES";
        public const string ManageRankSeasons = "MANAGE_RANK_SEASONS";
        public const string FinalizeRankSeasons = "FINALIZE_RANK_SEASONS";

        // ==============================
        // SUPPORT
        // ==============================
        public const string ViewSupport = "VIEW_SUPPORT";
        public const string ManageSupport = "MANAGE_SUPPORT";
        public const string ViewGeneralSupport = "VIEW_GENERAL_SUPPORT";
        public const string ManageGeneralSupport = "MANAGE_GENERAL_SUPPORT";

        // ==============================
        // ALL PERMISSIONS
        // ==============================
        public static readonly string[] All =
        {
            // Dashboard
            ViewAdminDashboard,
            ViewOwnerDashboard,

            // User
            ViewUsers,
            CreateUser,
            UpdateUser,
            DeleteUser,
            UpdateUserStatus,
            UpdateUserRoles,

            // Role / Permission
            ViewRoles,
            ViewPermissions,
            ManageRolePermissions,

            // Sport
            ViewSports,
            CreateSport,
            UpdateSport,
            DeleteSport,

            // Venue
            ViewVenues,
            CreateVenue,
            UpdateOwnVenue,

            // Court
            ViewCourts,
            ManageOwnCourts,
            OperateCourts,

            // Booking
            CreateBooking,
            ViewOwnBookings,
            ViewOwnerBookings,
            ManageBookings,
            ManageOpenPlayParticipants,

            // Payment
            ViewPayments,
            RefundPayment,

            // Voucher
            ViewVouchers,
            ManageVouchers,

            // Review
            CreateReview,
            ModerateReviews,

            // Team
            ViewTeams,
            CreateTeam,
            ManageTeams,

            // Tournament
            ViewTournaments,
            RegisterTournament,
            ManageTournaments,
            DeleteTournaments,

            // Match
            ViewMatches,
            ManageMatches,
            ManageRankSeasons,
            FinalizeRankSeasons,

            // Support
            ViewSupport,
            ManageSupport,
            ViewGeneralSupport,
            ManageGeneralSupport
        };
    }
}
