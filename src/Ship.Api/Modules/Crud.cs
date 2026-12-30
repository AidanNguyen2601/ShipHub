using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Ship.Api.Core;
using Ship.Api.Data;

namespace Ship.Api.Modules;

public static class Crud
{
    /// <summary>Thêm và sửa một danh mục: POST để thêm, PUT /{id} để sửa. Chỉ chép cột của bảng; cột ẩn khỏi JSON và cột trong keep giữ nguyên.</summary>
    public static void Editable<T>(this RouteGroupBuilder g, string path, string label, Func<T, Ops, Task>? check = null, string[]? keep = null, params Role[] roles) where T : Entity, new()
    {
        async Task<object> Save(int id, T dto, Ops ops) => await ops.Run(async () =>
        {
            var db = ops.Db;
            if (check is not null) await check(dto, ops);
            var e = id == 0 ? new T() : await db.Set<T>().FirstOrDefaultAsync(x => x.Id == id) ?? throw AppError.NotFound(label);
            foreach (var p in db.Entry(e).Metadata.GetProperties())
            {
                var clr = p.PropertyInfo;
                if (clr is null || p.IsPrimaryKey() || keep?.Contains(p.Name) == true || clr.IsDefined(typeof(JsonIgnoreAttribute), true)) continue;
                var v = clr.GetValue(dto);
                clr.SetValue(e, v is string s ? s.Trim() : v ?? (clr.PropertyType == typeof(string) ? "" : null));
            }
            if (id == 0) db.Add(e);
            await db.SaveChangesAsync();
            ops.Log((id == 0 ? "Thêm " : "Sửa ") + label.ToLower(), $"{typeof(T).GetProperty("Name")?.GetValue(e) ?? typeof(T).GetProperty("Code")?.GetValue(e) ?? e.Id}");
            return new { e.Id };
        });
        // Danh mục cấu hình dùng chung cho mọi khu vực: người bị giới hạn khu vực không sửa được.
        g.MapPost(path, (T dto, Ops ops) => Save(0, dto, ops)).Allow(roles).WholeCompany();
        g.MapPut(path + "/{id:int}", (int id, T dto, Ops ops) => Save(id, dto, ops)).Allow(roles).WholeCompany();
    }
    public static void Remove<T>(this RouteGroupBuilder g, string path, string label, params Role[] roles) where T : Entity =>
        g.MapDelete(path + "/{id:int}", (int id, Ops ops) => ops.Run(async () =>
        {
            var e = await ops.Db.Set<T>().FirstOrDefaultAsync(x => x.Id == id) ?? throw AppError.NotFound(label);
            ops.Db.Remove(e);
            ops.Log("Xóa " + label.ToLower(), $"{typeof(T).GetProperty("Name")?.GetValue(e) ?? id}");
        })).Allow(roles).WholeCompany();
}
