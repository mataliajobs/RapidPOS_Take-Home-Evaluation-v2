using System.Data;
using Microsoft.Data.SqlClient;
using Dapper;
using GolfWarehouse.PosApi.Models.DTOs;

public class PsDocHdrService
{
    private readonly string _conn;
    public PsDocHdrService(IConfiguration cfg)
    {
        _conn = cfg.GetConnectionString("GolfWarehouse")
                ?? throw new InvalidOperationException("Connection string 'GolfWarehouse' not found.");
    }

    public async Task<long> InsertAsync(PsDocHdrDto dto)
    {
        // MA-2025/11/07 Added input validation to ensure that the transaction payload 
        if (dto == null) throw new ArgumentNullException(nameof(dto));
        if (dto.Items == null || !dto.Items.Any()) throw new InvalidOperationException("At least one line item is required.");

        await using var conn = new SqlConnection(_conn);
        await conn.OpenAsync();
        using var tran = conn.BeginTransaction();

        try
        {
            //MA-2025/11/07 #1 allocate new DOC_ID 
            long newDocId = await conn.QuerySingleAsync<long>(
                "SELECT ISNULL(MAX(DOC_ID),0) + 1 FROM PS_DOC_HDR WITH (TABLOCKX)",
                transaction: tran);

            //MA-2025/11/07 #2 ticket number (if not provided)
            var tktNo = string.IsNullOrWhiteSpace(dto.TktNo)
                ? $"TKT-{DateTime.UtcNow:yyyyMMdd}-{newDocId:D6}"
                : dto.TktNo;

            //MA-2025/11/07 optional: validate STR/STA existence (you already do elsewhere but safe to double check)
            var strExists = await conn.QuerySingleOrDefaultAsync<int?>(
                "SELECT 1 FROM PS_STR WHERE STR_ID = @str", new { str = dto.StrId }, tran);
            if (strExists != 1) throw new InvalidOperationException($"Store '{dto.StrId}' does not exist.");

            var staExists = await conn.QuerySingleOrDefaultAsync<int?>(
                "SELECT 1 FROM PS_STA WHERE STR_ID = @str AND STA_ID = @sta", new { str = dto.StrId, sta = dto.StaId }, tran);
            if (staExists != 1) throw new InvalidOperationException($"Station '{dto.StaId}' for store '{dto.StrId}' does not exist.");

            //MA-2025/11/07 #3 prepare to insert header
            var docGuid = dto.DocGuid ?? Guid.NewGuid();
            var insertHdrSql = @"
                INSERT INTO PS_DOC_HDR (DOC_ID, STR_ID, STA_ID, DRW_ID, DRW_SESSION_ID, TKT_NO, DOC_TYP, CUST_NO,
                    LINS, LIN_TOT, TAX_COD, CUST_PO_NO, SLS_REP, STK_LOC_ID, PRC_LOC_ID, REF, DOC_GUID, TKT_DT, LST_MAINT_DT, LST_MAINT_USR_ID)
                VALUES (@DOC_ID, @STR_ID, @STA_ID, @DRW_ID, @DRW_SESSION_ID, @TKT_NO, @DOC_TYP, @CUST_NO,
                    @LINS, @LIN_TOT, @TAX_COD, @CUST_PO_NO, @SLS_REP, @STK_LOC_ID, @PRC_LOC_ID, @REF, @DOC_GUID, @TKT_DT, GETDATE(), @LST_MAINT_USR_ID);
                ";
            await conn.ExecuteAsync(insertHdrSql, new
            {
                DOC_ID = newDocId,
                STR_ID = dto.StrId,
                STA_ID = dto.StaId,
                DRW_ID = dto.DrwId,
                DRW_SESSION_ID = dto.DrwSessionId,
                TKT_NO = tktNo,
                DOC_TYP = dto.DocTyp,
                CUST_NO = dto.CustNo,
                LINS = 0,
                LIN_TOT = 0m,
                TAX_COD = dto.TaxCod,
                CUST_PO_NO = (string?)null,
                SLS_REP = dto.SlsRep,
                STK_LOC_ID = dto.StkLocId ?? dto.StrId,
                PRC_LOC_ID = dto.PrcLocId ?? dto.StrId,
                REF = dto.Ref,
                DOC_GUID = docGuid,
                TKT_DT = dto.TktDt ?? DateTime.UtcNow,
                LST_MAINT_USR_ID = dto.LstMaintUsrId
            }, tran);

            //MA-2025/11/07 #4 Payment Line Process. must process each line: lookup item, price, check inventory, insert PS_DOC_LIN, update IM_INV
            int seq = 1;
            decimal subTotal = 0m;
            decimal taxTotal = 0m; // placeholder if you need taxes
            foreach (var line in dto.Items)
            {
                // lookup item and location price
                var pr = await conn.QueryFirstOrDefaultAsync<dynamic>(
                    @"
                    SELECT i.ITEM_NO, i.DESCR, i.PRC_1, i.TAX_CATEG_COD, i.PREF_UNIT,
                           p.PRC as LOC_PRC
                    FROM IM_ITEM i
                    LEFT JOIN IM_PRC p ON p.ITEM_NO = i.ITEM_NO AND p.LOC_ID = @loc AND p.DIM_1_UPR = @d1 AND p.DIM_2_UPR = @d2 AND p.DIM_3_UPR = @d3
                    WHERE i.ITEM_NO = @itemNo",
                    new { itemNo = line.ItemNo, loc = dto.PrcLocId ?? dto.StrId, d1 = line.Dim1 ?? "*", d2 = line.Dim2 ?? "*", d3 = line.Dim3 ?? "*" }, tran);

                if (pr == null) throw new InvalidOperationException($"Item not found: {line.ItemNo}");

                decimal unitPrice = line.PriceOverride ?? (pr.LOC_PRC ?? pr.PRC_1 ?? 0m);
                decimal qty = line.Qty;
                decimal ext = Math.Round(unitPrice * qty, 2);
                subTotal += ext;

                // check inventory
                var invQty = await conn.QuerySingleOrDefaultAsync<decimal?>(
                    "SELECT ISNULL(QTY_ON_HND,0) FROM IM_INV WHERE ITEM_NO = @item AND LOC_ID = @loc",
                    new { item = line.ItemNo, loc = dto.StkLocId ?? dto.StrId }, tran) ?? 0m;

                if (invQty < qty) throw new InvalidOperationException($"Insufficient inventory for item '{line.ItemNo}' in location '{dto.StkLocId ?? dto.StrId}'. Available: {invQty}");

                // simple tax placeholder; set to 0 or plug your tax logic
                decimal lineTax = 0m;

                // insert PS_DOC_LIN
                var insertLine = @"
                                INSERT INTO PS_DOC_LIN (
                                    DOC_ID, LIN_SEQ_NO, STR_ID, STA_ID, TKT_NO, LIN_TYP, PRC, ITEM_NO, DESCR, RETAIL_VAL,
                                    CALC_PRC, EXT_COST, STK_LOC_ID, PRC_LOC_ID, QTY_SOLD, QTY_NUMER, QTY_DENOM, SELL_UNIT, EXT_PRC,
                                    IS_TXBL, LIN_GUID, TAX_CATEG, CALC_EXT_PRC, GROSS_EXT_PRC, TAX_AMT_ALLOC
                                ) VALUES (
                                    @DOC_ID, @LIN_SEQ_NO, @STR_ID, @STA_ID, @TKT_NO, @LIN_TYP, @PRC, @ITEM_NO, @DESCR, @RETAIL_VAL,
                                    @CALC_PRC, @EXT_COST, @STK_LOC_ID, @PRC_LOC_ID, @QTY_SOLD, 1, 1, @SELL_UNIT, @EXT_PRC,
                                    @IS_TXBL, @LIN_GUID, @TAX_CATEG, @CALC_EXT_PRC, @GROSS_EXT_PRC, @TAX_AMT_ALLOC
                                )";
                await conn.ExecuteAsync(insertLine, new
                {
                    DOC_ID = newDocId,
                    LIN_SEQ_NO = seq,
                    STR_ID = dto.StrId,
                    STA_ID = dto.StaId,
                    TKT_NO = tktNo,
                    LIN_TYP = line.LinTyp ?? "S",
                    PRC = unitPrice,
                    ITEM_NO = line.ItemNo,
                    DESCR = line.Descr ?? (string)pr.DESCR,
                    RETAIL_VAL = unitPrice,
                    CALC_PRC = unitPrice,
                    EXT_COST = ext,
                    STK_LOC_ID = dto.StkLocId ?? dto.StrId,
                    PRC_LOC_ID = dto.PrcLocId ?? dto.StrId,
                    QTY_SOLD = qty,
                    SELL_UNIT = pr.PREF_UNIT ?? "EACH",
                    EXT_PRC = ext,
                    IS_TXBL = 'Y',
                    LIN_GUID = Guid.NewGuid(),
                    TAX_CATEG = pr.TAX_CATEG_COD,
                    CALC_EXT_PRC = ext,
                    GROSS_EXT_PRC = ext,
                    TAX_AMT_ALLOC = lineTax
                }, tran);

                //MA-2025/11/07 #5 decrement inventory
                var updInv = @"UPDATE IM_INV SET QTY_ON_HND = QTY_ON_HND - @qty WHERE ITEM_NO = @item AND LOC_ID = @loc";
                await conn.ExecuteAsync(updInv, new { qty = qty, item = line.ItemNo, loc = dto.StkLocId ?? dto.StrId }, tran);

                seq++;
                taxTotal += lineTax;
            } // end foreach line

            //MA-2025/11/07 #6 update header LINS & LIN_TOT using calculated values
            var lineCount = dto.Items.Count;
            var updateHdrSql = @"UPDATE PS_DOC_HDR SET LINS = @LINS, LIN_TOT = @LIN_TOT, LST_MAINT_DT = GETDATE() WHERE DOC_ID = @DOC_ID";
            await conn.ExecuteAsync(updateHdrSql, new { LINS = lineCount, LIN_TOT = subTotal, DOC_ID = newDocId }, tran);

            //MA-2025/11/07 #7 insert PS_DOC_HDR_TOT: this is for summary totals
            decimal grandTotal = subTotal + taxTotal;
            decimal paid = dto.Payments?.Sum(p => p.Amount) ?? 0m;
            decimal change = Math.Max(0m, paid - grandTotal);
            var insertTot = @"
                            INSERT INTO PS_DOC_HDR_TOT (DOC_ID, TOT_TYP, HAS_TAX_OVRD, LINS, SUB_TOT, TAX_AMT, TOT_TND, TOT_CHNG, TOT, AMT_DUE, TOT_HDR_DISC, TOT_LIN_DISC, TOT_HDR_DISCNTBL_AMT, TOT_TIP_AMT, TOT_WEIGHT, TOT_CUBE)
                            VALUES (@DOC_ID, 'S', '!', @LINS, @SUB_TOT, @TAX_AMT, @TOT_TND, @TOT_CHNG, @TOT, @AMT_DUE, 0, 0, 0, 0,0,0)";
            await conn.ExecuteAsync(insertTot, new
            {
                DOC_ID = newDocId,
                LINS = lineCount,
                SUB_TOT = subTotal,
                TAX_AMT = taxTotal,
                TOT_TND = paid,
                TOT_CHNG = change,
                TOT = grandTotal,
                AMT_DUE = Math.Max(0m, grandTotal - paid)
            }, tran);

            //MA-2025/11/07 #8 insert payments if provided
            if (dto.Payments != null && dto.Payments.Any())
            {
                int pseq = 1;
                var insertPmtSql = @"
                            INSERT INTO PS_DOC_PMT (DOC_ID, PMT_SEQ_NO, PAY_COD_TYP, AMT, STR_ID, FINAL_PMT, STA_ID, TKT_NO, CURNCY_COD, PAY_DAT, PMT_LIN_TYP, HOME_CURNCY_AMT, TIP_AMT, EXCH_LOSS, EDC_AUTH_FLG)
                            VALUES (@DOC_ID, @PMT_SEQ_NO, @PAY_COD_TYP, @AMT, @STR_ID, 'Y', @STA_ID, @TKT_NO, 'HOME', GETDATE(), 'T',0,0,0,'O')";
                foreach (var p in dto.Payments)
                {
                    await conn.ExecuteAsync(insertPmtSql, new
                    {
                        DOC_ID = newDocId,
                        PMT_SEQ_NO = pseq++,
                        PAY_COD_TYP = p.Method,
                        AMT = p.Amount,
                        STR_ID = dto.StrId,
                        STA_ID = dto.StaId,
                        TKT_NO = tktNo
                    }, tran);
                }
            }

            tran.Commit();

            return newDocId;
        }
        catch
        {
            tran.Rollback();
            throw;
        }
    }

    //MA-2025/11/07 this is to return last DOC_ID 
    public async Task<dynamic?> GetByIdAsync(long docId)
    {
        using var conn = new SqlConnection(_conn);
        var sql = "SELECT TOP 1 * FROM PS_DOC_HDR WHERE DOC_ID = @DOC_ID";
        return await conn.QuerySingleOrDefaultAsync<dynamic>(sql, new { DOC_ID = docId });
    }
}
