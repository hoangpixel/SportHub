using SportHub.API.Helpers;

namespace SportHub.API.Data.Seed;

// ADMIN gets the full permission catalog. Other roles receive explicit defaults.
public static class DefaultRolePermissions
{
    public static readonly IReadOnlyDictionary<string,string[]> Matrix = new Dictionary<string,string[]>
    {
        ["USER"]=[Permissions.ViewSports,Permissions.ViewVenues,Permissions.ViewCourts,Permissions.CreateBooking,
            Permissions.ViewOwnBookings,Permissions.ViewTeams,Permissions.CreateTeam,Permissions.ViewTournaments,
            Permissions.RegisterTournament,Permissions.ViewMatches,Permissions.CreateReview,Permissions.ViewSupport],
        ["OWNER"]=[Permissions.ViewSports,Permissions.ViewVenues,Permissions.ViewCourts,Permissions.CreateBooking,
            Permissions.ViewOwnBookings,Permissions.ViewTeams,Permissions.CreateTeam,Permissions.ViewTournaments,
            Permissions.RegisterTournament,Permissions.ManageTournaments,Permissions.ViewMatches,Permissions.CreateReview,Permissions.ViewSupport,
            Permissions.ViewOwnerDashboard,Permissions.CreateVenue,Permissions.UpdateOwnVenue,Permissions.ManageOwnCourts,
            Permissions.OperateCourts,Permissions.ViewOwnerBookings,Permissions.ManageBookings,Permissions.ManageOpenPlayParticipants,Permissions.ModerateReviews],
        ["STAFF"]=[Permissions.OperateCourts,Permissions.ViewUsers,Permissions.ViewSports,Permissions.ViewVenues,
            Permissions.ViewCourts,Permissions.ManageBookings,Permissions.ModerateReviews,Permissions.ViewTeams,
            Permissions.ViewTournaments,Permissions.ManageTournaments,Permissions.ViewMatches,Permissions.ManageMatches,
            Permissions.ViewSupport,Permissions.ManageSupport,Permissions.ManageOpenPlayParticipants],
        ["ADMIN"]=Permissions.All,
    };
}
