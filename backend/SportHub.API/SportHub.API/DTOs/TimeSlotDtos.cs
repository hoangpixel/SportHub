using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace SportHub.API.DTOs
{
    public class CreateTimeSlotDto
    {
        [Required, JsonRequired]
        public TimeSpan StartTime { get; set; }

        [Required, JsonRequired]
        public TimeSpan EndTime { get; set; }
    }

    public class UpdateTimeSlotDto : CreateTimeSlotDto
    {
        public bool IsActive { get; set; } = true;
    }

    public class TimeSlotDto
    {
        public int Id { get; set; }
        public TimeSpan StartTime { get; set; }
        public TimeSpan EndTime { get; set; }
        public bool IsActive { get; set; }
    }
}
