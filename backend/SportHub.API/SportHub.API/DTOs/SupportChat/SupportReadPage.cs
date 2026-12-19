namespace SportHub.API.DTOs.Support;

// Spring-style page fields; canonical routes use zero-based Number. Legacy routes keep their DTOs.
public sealed record SupportReadPage<T>(IReadOnlyList<T> Content, int Number, int Size, int TotalElements)
{
    public int TotalPages => (int)((TotalElements + (long)Size - 1) / Size);
    public int NumberOfElements => Content.Count;
    public bool First => Number == 0;
    public bool Last => Number >= TotalPages - 1;
    public bool Empty => Content.Count == 0;
}
