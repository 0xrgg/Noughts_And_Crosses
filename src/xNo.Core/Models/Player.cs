namespace xNo.Core.Models
{
    public class Player
    {
        public Guid Id { get; init; } = Guid.NewGuid();
        public bool IsCpu { get; init; }
        public required string Name { get; set; }
        public int Wins { get; set; }

    }


}
