namespace GolfWarehouse.PosApi.Models
{
    // MA-2025/11/07 Implemented for testing connection purposes only
    public class TestConnectionResult
    {
        public string Message { get; set; } = null!;
        public string ServerTime { get; set; } = null!;       
        public string Environment { get; set; } = null!;
        public string Host { get; set; } = null!;
        public bool ConnectionStringDetected { get; set; }
        public string ConnectionStringMasked { get; set; } = null!; 
        public string DbPing { get; set; } = null!;       
    }
}
