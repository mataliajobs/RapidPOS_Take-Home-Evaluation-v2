using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using GolfWarehouse.PosApi.Models;         
using GolfWarehouse.PosApi.Models.DTOs; 

namespace GolfWarehouse.PosApi.Controllers
{
    [ApiController]
    [Route("api/pos/doc_hdr")]
    public class PsDocHdrController : ControllerBase
    {
        private readonly PsDocHdrService _svc;
        public PsDocHdrController(PsDocHdrService svc) => _svc = svc;

        [HttpPost]
        // MA-2025/11/07 This section initializes and populates PsDocHdrDto details.
        public async Task<IActionResult> Create([FromBody] PsDocHdrDto dto)
        {
            // MA-2025/11/07 Implemented try-catch block to handle exceptions and return exact error details in the ApiResponse.
            try
            {
                var docId = await _svc.InsertAsync(dto);

                var payload = new { docId };
                var response = ApiResponse<object>.Success(payload, "Inserted successfully");

                // Return 201 Created with body using ApiResponse wrapper
                return CreatedAtAction(nameof(GetById), new { docId = docId }, response);
            }
            catch (SqlException sqlEx)
            {
                var msg = $"Database error: {sqlEx.Message}";
                var err = ApiResponse<string>.Fail(msg);
                return BadRequest(err);
            }
            catch (InvalidOperationException invEx)
            {
                var err = ApiResponse<string>.Fail(invEx.Message);
                return BadRequest(err);
            }
            catch (KeyNotFoundException notFoundEx)
            {
                var err = ApiResponse<string>.Fail(notFoundEx.Message);
                return NotFound(err);
            }
            catch (Exception ex)
            {
                var err = ApiResponse<string>.Fail($"Unexpected error: {ex.Message}");
                return StatusCode(500, err);
            }
        }

        [HttpGet("{docId:long}")]
        public async Task<IActionResult> GetById(long docId)
        {
            try
            {
                var hdr = await _svc.GetByIdAsync(docId);
                if (hdr == null) return NotFound(ApiResponse<string>.Fail("Record not found."));
                return Ok(ApiResponse<object>.Success(hdr, "Fetched successfully"));
            }
            catch (Exception ex)
            {
                return StatusCode(500, ApiResponse<string>.Fail($"Unexpected error: {ex.Message}"));
            }
        }
    }
}
