using SportHub.API.Entities;

namespace SportHub.API.Services;

public sealed record BookingCustomerInfo(int? Id, string Name, string? Email, string? Phone, bool IsGuest);

public static class BookingCustomerView
{
    public static BookingCustomerInfo From(Booking booking)
    {
        if (booking.UserId.HasValue)
        {
            var fullName = booking.User?.Profile?.FullName;
            var name = string.IsNullOrWhiteSpace(fullName)
                ? booking.User?.Username ?? $"User #{booking.UserId.Value}"
                : fullName.Trim();
            return new(
                booking.UserId,
                name,
                booking.User?.Email,
                booking.ContactPhone ?? booking.User?.Profile?.Phone,
                false);
        }

        return new(
            null,
            string.IsNullOrWhiteSpace(booking.GuestName) ? "Khách vãng lai" : booking.GuestName.Trim(),
            null,
            booking.GuestPhone ?? booking.ContactPhone,
            true);
    }
}
