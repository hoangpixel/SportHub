namespace SportHub.API.Helpers;

public static class PermissionCatalog
{
    public static readonly IReadOnlyDictionary<string, (string Module, string Description)> Definitions =
        new Dictionary<string, (string, string)>(StringComparer.Ordinal)
        {
            [Permissions.ViewAdminDashboard] = ("Dashboard", "Xem tổng quan quản trị."),
            [Permissions.ViewOwnerDashboard] = ("Dashboard", "Xem tổng quan cơ sở thuộc phạm vi quản lý."),
            [Permissions.ViewUsers] = ("Users", "Xem danh sách và chi tiết tài khoản."),
            [Permissions.CreateUser] = ("Users", "Tạo tài khoản người dùng."),
            [Permissions.UpdateUser] = ("Users", "Cập nhật hồ sơ tài khoản."),
            [Permissions.DeleteUser] = ("Users", "Xóa tài khoản theo các ràng buộc dữ liệu."),
            [Permissions.UpdateUserStatus] = ("Users", "Thay đổi trạng thái tài khoản."),
            [Permissions.UpdateUserRoles] = ("Access", "Gán hoặc thu hồi vai trò cho tài khoản khác."),
            [Permissions.ViewRoles] = ("Access", "Xem vai trò và các quyền đang được gán."),
            [Permissions.ViewPermissions] = ("Access", "Xem toàn bộ danh mục quyền."),
            [Permissions.ManageRolePermissions] = ("Access", "Tạo vai trò và thay thế danh sách quyền của vai trò."),
            [Permissions.ViewSports] = ("Sports", "Xem môn thể thao."),
            [Permissions.CreateSport] = ("Sports", "Tạo môn thể thao."),
            [Permissions.UpdateSport] = ("Sports", "Cập nhật môn thể thao."),
            [Permissions.DeleteSport] = ("Sports", "Xóa môn thể thao theo các ràng buộc dữ liệu."),
            [Permissions.ViewVenues] = ("Venues", "Xem cơ sở thể thao."),
            [Permissions.CreateVenue] = ("Venues", "Tạo cơ sở thể thao."),
            [Permissions.UpdateOwnVenue] = ("Venues", "Quản lý cơ sở trong phạm vi được phép."),
            [Permissions.ViewCourts] = ("Courts", "Xem sân và lịch sân."),
            [Permissions.ManageOwnCourts] = ("Courts", "Quản lý sân thuộc phạm vi cơ sở của mình."),
            [Permissions.OperateCourts] = ("Courts", "Vận hành sân, nhận khách và kết thúc lượt sử dụng trong phạm vi cho phép."),
            [Permissions.CreateBooking] = ("Bookings", "Tạo lượt đặt sân."),
            [Permissions.ViewOwnBookings] = ("Bookings", "Xem lượt đặt của chính mình."),
            [Permissions.ViewOwnerBookings] = ("Bookings", "Xem lượt đặt thuộc cơ sở quản lý."),
            [Permissions.ManageBookings] = ("Bookings", "Quản lý lượt đặt theo phạm vi được phép."),
            [Permissions.ManageOpenPlayParticipants] = ("Open Play", "Quản lý participant Open Play theo phạm vi cơ sở được giao."),
            [Permissions.ViewPayments] = ("Payments", "Xem thông tin thanh toán."),
            [Permissions.RefundPayment] = ("Payments", "Thực hiện hoàn tiền theo nghiệp vụ được hỗ trợ."),
            [Permissions.ViewVouchers] = ("Vouchers", "Xem mã giảm giá."),
            [Permissions.ManageVouchers] = ("Vouchers", "Quản lý mã giảm giá."),
            [Permissions.CreateReview] = ("Reviews", "Gửi đánh giá."),
            [Permissions.ModerateReviews] = ("Reviews", "Kiểm duyệt đánh giá."),
            [Permissions.ViewTeams] = ("Teams", "Xem đội thể thao."),
            [Permissions.CreateTeam] = ("Teams", "Tạo đội thể thao."),
            [Permissions.ManageTeams] = ("Teams", "Quản lý đội trong phạm vi được phép."),
            [Permissions.ViewTournaments] = ("Tournaments", "Xem giải đấu."),
            [Permissions.RegisterTournament] = ("Tournaments", "Đăng ký đội tham gia giải theo điều kiện nghiệp vụ."),
            [Permissions.ManageTournaments] = ("Tournaments", "Quản lý giải, duyệt danh sách đội và nhánh đấu."),
            [Permissions.DeleteTournaments] = ("Tournaments", "Xóa giải chưa có hồ sơ đăng ký hoặc lịch thi đấu."),
            [Permissions.ViewMatches] = ("Matches", "Xem trận đấu."),
            [Permissions.ManageMatches] = ("Matches", "Bắt đầu trận, xếp lịch và ghi kết quả theo các kiểm tra nghiệp vụ."),
            [Permissions.ManageRankSeasons] = ("Rank Seasons", "Quản lý mùa: tạo, kích hoạt, đóng nhận trận và hủy mùa rỗng theo gate; không tự có quyền Finalize."),
            [Permissions.FinalizeRankSeasons] = ("Rank Seasons", "Chốt snapshot và reset Elo 50% khi có quyền riêng, dữ liệu hợp lệ và runtime cho phép. Cấp mặc định cho ADMIN."),
            [Permissions.ViewSupport] = ("Support", "Xem hội thoại hỗ trợ theo phạm vi được phép."),
            [Permissions.ManageSupport] = ("Support", "Tiếp nhận và xử lý hội thoại hỗ trợ."),
            [Permissions.ViewGeneralSupport] = ("Support", "Xem hội thoại hỗ trợ GENERAL với vai trò STAFF; không cho phép trả lời."),
            [Permissions.ManageGeneralSupport] = ("Support", "Xem và trả lời hội thoại GENERAL với vai trò STAFF; không tự cấp quyền quản trị phân công hoặc mở lại."),
        };
    public static void Validate()
    {
        if (Permissions.All.Distinct(StringComparer.Ordinal).Count() != Permissions.All.Length ||
            !Permissions.All.Order().SequenceEqual(Definitions.Keys.Order()))
        {
            throw new InvalidOperationException("Permission catalog contains duplicates or missing definitions.");
        }
    }
    public static string? Description(string name, string? stored) =>
        Definitions.TryGetValue(name, out var value)
            && (string.IsNullOrWhiteSpace(stored)
            || stored == $"Permission: {name}") ? value.Description : stored;
}
