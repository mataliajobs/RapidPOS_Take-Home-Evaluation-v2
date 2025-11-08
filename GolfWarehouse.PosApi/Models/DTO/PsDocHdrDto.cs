namespace GolfWarehouse.PosApi.Models.DTOs
{
    public class PsDocHdrDto
    {
        public long? DocId { get; set; }
        public string StrId { get; set; } = "";
        public string StaId { get; set; } = "";
        public string? DrwId { get; set; }
        public long? DrwSessionId { get; set; }
        public string TktNo { get; set; } = "";
        public string DocTyp { get; set; } = "T";
        public string? CustNo { get; set; }
        public int? Lins { get; set; }          
        public decimal? LinTot { get; set; }     
                                                
        public string? TaxCod { get; set; }
        public string? SlsRep { get; set; }
        public string? StkLocId { get; set; }
        public string? PrcLocId { get; set; }
        public string? Ref { get; set; }
        public DateTime? TktDt { get; set; }
        public Guid? DocGuid { get; set; }
        public string? LstMaintUsrId { get; set; }
        public List<PsDocLineDto> Items { get; set; } = new();
        public List<PsDocPaymentDto>? Payments { get; set; } = new(); 
    }

    public class PsDocLineDto
    {
        public string ItemNo { get; set; } = "";
        public string? Dim1 { get; set; } = "*";
        public string? Dim2 { get; set; } = "*";
        public string? Dim3 { get; set; } = "*";
        public decimal Qty { get; set; } = 1m;
        public decimal? PriceOverride { get; set; } = null;
        public string? LinTyp { get; set; } = "S"; 
        public string? Descr { get; set; } = null;  
    }

    public class PsDocPaymentDto
    {
        public string Method { get; set; } = "CASH";
        public decimal Amount { get; set; }


    }
}
