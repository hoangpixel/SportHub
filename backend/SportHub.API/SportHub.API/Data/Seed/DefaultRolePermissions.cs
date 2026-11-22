using SportHub.API.Helpers;

namespace SportHub.API.Data.Seed;

// Explicit existing defaults. New catalog entries do NOT automatically grant new powers to ADMIN.
public static class DefaultRolePermissions
{
    public static readonly IReadOnlyDictionary<string,string[]> Matrix = new Dictionary<string,string[]>
    {
        ["USER"]=[Permissions.ViewSports,Permissions.ViewVenues,Permissions.ViewCourts,Permissions.CreateBooking,
            Permissions.ViewOwnBookings,Permissions.ViewTeams,Permissions.CreateTeam,Permissions.ViewTournaments,
            Permissions.RegisterTournament,Permissions.ViewMatches,Permissions.CreateReview,Permissions.ViewSupport],
        ["OWNER"]=[Permissions.ViewSports,Permissions.ViewVenues,Permissions.ViewCourts,Permissions.CreateBooking,
            Permissions.ViewOwnBookings,Permissions.ViewTeams,Permissions.CreateTeam,Permissions.ViewTournaments,
            Permissions.RegisterTournament,Permissions.ViewMatches,Permissions.CreateReview,Permissions.ViewSupport,
            Permissions.ViewOwnerDashboard,Permissions.CreateVenue,Permissions.UpdateOwnVenue,Permissions.ManageOwnCourts,
            Permissions.OperateCourts,Permissions.ViewOwnerBookings],
        ["STAFF"]=[Permissions.OperateCourts,Permissions.ViewUsers,Permissions.ViewSports,Permissions.ViewVenues,
            Permissions.ViewCourts,Permissions.ManageBookings,Permissions.ModerateReviews,Permissions.ViewTeams,
            Permissions.ViewTournaments,Permissions.ManageTournaments,Permissions.ViewMatches,Permissions.ManageMatches,
            Permissions.ViewSupport,Permissions.ManageSupport],
        ["ADMIN"]=[Permissions.ViewAdminDashboard,Permissions.ViewOwnerDashboard,Permissions.ViewUsers,Permissions.CreateUser,
            Permissions.UpdateUser,Permissions.DeleteUser,Permissions.UpdateUserStatus,Permissions.UpdateUserRoles,
            Permissions.ViewRoles,Permissions.ViewPermissions,Permissions.ManageRolePermissions,Permissions.ViewSports,
            Permissions.CreateSport,Permissions.UpdateSport,Permissions.DeleteSport,Permissions.ViewVenues,Permissions.CreateVenue,
            Permissions.UpdateOwnVenue,Permissions.ViewCourts,Permissions.ManageOwnCourts,Permissions.OperateCourts,
            Permissions.CreateBooking,Permissions.ViewOwnBookings,Permissions.ViewOwnerBookings,Permissions.ManageBookings,
            Permissions.ViewPayments,Permissions.RefundPayment,Permissions.ViewVouchers,Permissions.ManageVouchers,
            Permissions.CreateReview,Permissions.ModerateReviews,Permissions.ViewTeams,Permissions.CreateTeam,Permissions.ManageTeams,
            Permissions.ViewTournaments,Permissions.RegisterTournament,Permissions.ManageTournaments,Permissions.ViewMatches,
            Permissions.ManageMatches,Permissions.ViewSupport,Permissions.ManageSupport],
    };
}
