// MA-2025/11/07 Implemented standardized ApiResponse return format.
namespace GolfWarehouse.PosApi.Models
{
    public class ApiResponse<T>
    {
        public bool IsError { get; set; }
        public string Message { get; set; } = string.Empty;
        public T? Data { get; set; }

        public static ApiResponse<T> Success(T data, string message = "Success")
            => new() { IsError = false, Message = message, Data = data };

        public static ApiResponse<T> Fail(string message)
            => new() { IsError = true, Message = message, Data = default };
    }
}
