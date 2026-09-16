using SportHub.API.DTOs.Booking;
using SportHub.API.Entities;
using SportHub.API.Repositories;
using SportHub.API.Enums;
using SportHub.API.Exceptions;

namespace SportHub.API.Services
{
    public class BookingService : IBookingService
    {
        private readonly IBookingRepository _bookingRepository;

        public BookingService(
            IBookingRepository bookingRepository)
        {
            _bookingRepository = bookingRepository;
        }

        public async Task<BookingResponse> CreateBookingAsync(
            int userId,
            CreateBookingRequest request)
        {
            if (request.TimeSlotIds == null ||
                request.TimeSlotIds.Count == 0)
            {
                throw new ArgumentException(
                    "Bạn phải chọn ít nhất một time slot."
                );
            }

            var slotIds = request.TimeSlotIds
                .Distinct()
                .ToList();

            foreach (var slotId in slotIds)
            {
                var bookingConflict =
                    await _bookingRepository
                        .HasBookingConflictAsync(
                            request.CourtId,
                            request.Date,
                            slotId
                        );

                if (bookingConflict)
                {
                    throw new ConflictException(
                        $"Time slot {slotId} đã được đặt."
                    );
                }

                // TODO:
                // check Match conflict từ Người 4
            }

            var booking = new Booking
            {
                UserId = userId,
                BookingDate = request.Date,

                Status = BookingStatus.Pending,

                Subtotal = 0,
                Discount = 0,
                TotalAmount = 0
            };

            foreach (var slotId in slotIds)
            {
                booking.BookingDetails.Add(
                    new BookingDetail
                    {
                        CourtId = request.CourtId,
                        TimeSlotId = slotId,
                        Date = request.Date,

                        // Bước sau lấy giá thật từ CourtPrice
                        Price = 0
                    }
                );
            }

            await _bookingRepository.AddBookingAsync(booking);

            await _bookingRepository.SaveChangesAsync();

            return new BookingResponse
            {
                Id = booking.Id,
                UserId = booking.UserId,
                BookingDate = booking.BookingDate,
                Status = booking.Status.ToString(),
                Subtotal = booking.Subtotal,
                Discount = booking.Discount,
                TotalAmount = booking.TotalAmount
            };
        }

        public async Task<AvailabilityResponse>
            GetAvailabilityAsync(
                int courtId,
                DateTime date)
        {
            var bookedSlotIds =
                await _bookingRepository
                    .GetBookedTimeSlotIdsAsync(
                        courtId,
                        date
                    );

            // TODO:
            // 1. lấy Schedule + TimeSlot + Price Người 2
            // 2. lấy MatchOccupancy Người 4
            // 3. ghép lại thành AvailabilityResponse

            return new AvailabilityResponse
            {
                CourtId = courtId,
                Date = date
            };
        }
    }
}