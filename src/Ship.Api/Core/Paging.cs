using Microsoft.EntityFrameworkCore;

namespace Ship.Api.Core;

/// <summary>Vị trí trang đã chỉnh cho hợp lệ: xóa hết dòng của trang cuối thì lùi về trang còn dữ liệu.</summary>
public readonly record struct PageAt(int Total, int Page, int Size) { public int Skip => (Page - 1) * Size; }
public record Paged<T>(int Total, int Page, List<T> Items);

public static class Paging
{
    public const int Default = 50, Max = 100;
    /// <summary>Danh sách trả về nguyên mảng khi không gửi số trang, cho app điện thoại và ô chọn.</summary>
    public const int Whole = 500;

    public static async Task<PageAt> At<T>(this IQueryable<T> query, int? page, int? size, int max = Max)
    {
        var (total, s) = (await query.CountAsync(), Math.Clamp(size ?? Default, 1, max));
        return new(total, Math.Clamp(page ?? 1, 1, Math.Max(1, (total + s - 1) / s)), s);
    }
    public static async Task<Paged<T>> Paged<T>(this IQueryable<T> query, int? page, int? size)
    {
        var p = await query.At(page, size);
        return new(p.Total, p.Page, await query.Skip(p.Skip).Take(p.Size).ToListAsync());
    }
    public static async Task<object> PagedOrWhole<T>(this IQueryable<T> query, int? page, int? size) => page is null ? await query.Take(Whole).ToListAsync() : await query.Paged(page, size);
}
