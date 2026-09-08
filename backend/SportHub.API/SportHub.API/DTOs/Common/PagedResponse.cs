namespace SportHub.API.DTOs.Common
{
    public class PagedResponse<T>
    {
        public int Page { get; set; }

        public int Size { get; set; }

        public int TotalItems { get; set; }

        public int TotalPages { get; set; }

        public List<T> Items { get; set; } = new();
    }
}