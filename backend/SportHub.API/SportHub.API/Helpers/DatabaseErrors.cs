using Microsoft.EntityFrameworkCore;
using MySql.Data.MySqlClient;
using SportHub.API.Exceptions;

namespace SportHub.API.Helpers;

public static class DatabaseErrors
{
    public static async Task SaveAsync(DbContext context)
    {
        try
        {
            await context.SaveChangesAsync();
        }
        catch (DbUpdateException ex) when (ex.InnerException is MySqlException { Number: 1062 })
        {
            throw new ConflictException("Dữ liệu trùng với bản ghi đã tồn tại. Vui lòng tải lại và thử lại.");
        }
        catch (DbUpdateException ex) when (ex.InnerException is MySqlException { Number: 1451 or 1452 })
        {
            throw new ConflictException("Dữ liệu đang được tham chiếu hoặc dữ liệu liên quan đã thay đổi. Không thể thực hiện thao tác.");
        }
    }
}
