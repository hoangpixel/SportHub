namespace SportHub.API.Entities
{
    public enum DiscountType
    {
        Percent,
        FixedAmount
    }

    public class Voucher
    {
        public int Id { get; set; }

        public string Code { get; set; } = string.Empty;
        public DiscountType DiscountType { get; set; }
        public decimal DiscountValue { get; set; }
        public decimal MinAmount { get; set; }
        public DateTime ExpiryDate { get; set; }
        public int UsageLimit { get; set; }
        public bool IsActive { get; set; } = true;

        public ICollection<VoucherUsage> VoucherUsages { get; set; } = new List<VoucherUsage>();
    }
}
