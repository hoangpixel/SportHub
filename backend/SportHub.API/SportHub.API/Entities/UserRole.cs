namespace SportHub.API.Entities
{
    public class UserRole
    {
        public int Id { get; set; }

        public int UserId { get; set; }

        public int RoleId { get; set; }

        public DateTime CreatedAt { get; set; } = DateTime.Now;


        public User User { get; set; } = null!;

        public Role Role { get; set; } = null!;
    }
}