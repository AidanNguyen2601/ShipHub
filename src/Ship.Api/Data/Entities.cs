using System.ComponentModel.DataAnnotations.Schema;
using System.Text.Json.Serialization;

namespace Ship.Api.Data;

public enum Role { Admin, Owner, Operations, Dispatcher, DriverCare, Accountant, Support }
public enum ServiceKind { Now, SameDay }
public enum CustomerKind { Person, Shop, Company }
public enum DriverStatus { Pending, NeedMore, Active, Suspended, Rejected }
/// <summary>Waiting: hẹn giờ hoặc chờ gom chuyến. Searching: đang tìm tài xế. Assigned: tài xế đang tới lấy. Returning: có kiện không giao được, đang trả về.</summary>
public enum OrderStatus { Waiting, Searching, Assigned, AtPickup, Delivering, Returning, Completed, Cancelled }
public enum StopStatus { Pending, Arrived, Done, Failed, Returned }
/// <summary>Người trả cước: người gửi trả tiền mặt, người nhận trả tiền mặt, hoặc trừ ví.</summary>
public enum PayBy { SenderCash, ReceiverCash, Wallet }
public enum TripStatus { Planned, Searching, Active, Done, Cancelled }
public enum MatchBy { Invite, Open, Manual }
public enum Answer { Accepted, Declined, Expired, Revoked }
public enum By { Customer, Driver, Staff, System }
public enum AccountKind { Driver, Wallet, Cod, Bank, BankCod, Commission, TaxVat, TaxPit, Promo, Adjust }
public enum TxnKind { Delivery, Cod, TopUp, Withdraw, CodPayout, CancelFee, Adjust, Transfer, TaxPaid, Reverse }
public enum CashKind { TopUp, Withdraw, CodPayout }
public enum CashStatus { Waiting, Done, Refused }
public enum FeeStatus { Pending, Approved, Rejected }
public enum TicketKind { Lost, Damaged, Late, Attitude, Money, Other }
public enum TicketStatus { Open, Working, Closed }
public enum Source { Web, App, Api, Staff }
public enum ExtraKind { Fixed, Percent }

public abstract class Entity { public int Id { get; set; } }

/// <summary>Người đăng nhập được: nhân viên, tài xế, khách.</summary>
public abstract class Login : Entity
{
    public bool IsActive { get; set; } = true;
    [JsonIgnore] public string PasswordHash { get; set; } = "";
    [JsonIgnore] public Guid Stamp { get; set; } = Guid.NewGuid();
    [JsonIgnore] public int FailedLogins { get; set; }
    [JsonIgnore] public DateTimeOffset? LockedUntil { get; set; }
}
public class User : Login
{
    public string UserName { get; set; } = "";
    public string FullName { get; set; } = "";
    public string Phone { get; set; } = "";
    public Role Role { get; set; }
    public bool MustChangePassword { get; set; }
    /// <summary>Khu vực được giao; để trống là mọi khu vực.</summary>
    public List<int> RegionIds { get; set; } = [];
    /// <summary>Nhóm quyền. Vai trò chỉ còn là chức danh và trang mở đầu, trừ Quản trị luôn có mọi quyền.</summary>
    public List<int> GroupIds { get; set; } = [];
    /// <summary>Quyền cấp riêng cho người này, ngoài các nhóm.</summary>
    public List<string> Grants { get; set; } = [];
    /// <summary>Quyền thu hồi riêng, thắng cả nhóm lẫn quyền cấp riêng.</summary>
    public List<string> Denies { get; set; } = [];
}
public class PermGroup : Entity
{
    public string Name { get; set; } = "";
    public string Note { get; set; } = "";
    public List<string> Perms { get; set; } = [];
    /// <summary>Có mọi quyền, kể cả quyền thêm sau này.</summary>
    public bool Everything { get; set; }
    /// <summary>Nhóm hệ thống tạo theo vai trò: không xóa được.</summary>
    public Role? System { get; set; }
}
/// <summary>Một dòng nhật ký. Who giữ tên người làm lúc đó, kể cả khách, tài xế và lần đăng nhập sai.</summary>
public class AuditLog { public long Id { get; set; } public DateTimeOffset At { get; set; } public int? UserId { get; set; } public User? User { get; set; } public string Who { get; set; } = ""; public string Ip { get; set; } = ""; public string Action { get; set; } = ""; public string Detail { get; set; } = ""; public List<Change> Changes { get; set; } = []; public int Edits { get; set; } }
/// <summary>Giá trị trước và sau của một trường. Field "*" là cả dòng: thêm mới thì chỉ ghi tên, xóa thì ghi đủ giá trị cũ.</summary>
public record Change(string Table, string Key, string Field, string? From, string? To);
public class StoredFile { public Guid Id { get; set; } public string Owner { get; set; } = ""; public string Name { get; set; } = ""; public string ContentType { get; set; } = ""; public long Size { get; set; } public DateTimeOffset At { get; set; } }
/// <summary>Báo cáo động: một câu SQL chạy trên các view của lược đồ report bằng tài khoản chỉ đọc, kèm cách vẽ biểu đồ.</summary>
public class ReportDef : Entity
{
    public string Name { get; set; } = "";
    public string Group { get; set; } = "";
    public string Note { get; set; } = "";
    public string Sql { get; set; } = "";
    /// <summary>table, columns, bars hoặc number.</summary>
    public string Chart { get; set; } = "table";
    /// <summary>Cột làm nhãn và cột làm giá trị của biểu đồ; để trống là cột đầu và cột số đầu tiên.</summary>
    public string X { get; set; } = "";
    public string Y { get; set; } = "";
    public int? UserId { get; set; }
    public DateTimeOffset At { get; set; }
}
/// <summary>Bảng điều khiển của một người; UserId trống là bảng mặc định của công ty.</summary>
public class Board : Entity { public int? UserId { get; set; } public List<Widget> Widgets { get; set; } = []; public DateTimeOffset At { get; set; } }
/// <summary>Một ô trên bảng điều khiển. Kind: stats, todo, days, hours, report. W: số cột trên lưới 12 cột.</summary>
public record Widget(string Id, string Kind, int W, string? Report = null, string? View = null, string? Period = null, string? Title = null);

// ---------- Cài đặt, bảng giá ----------
/// <summary>Một dòng duy nhất: cách ghép tài xế, phí hủy, giới hạn tiền thu hộ, tài khoản nhận tiền.</summary>
public class Setting : Entity
{
    public string Company { get; set; } = "ShipHub";
    public string Hotline { get; set; } = "";
    public bool AutoInvite { get; set; } = true;
    public int InviteSeconds { get; set; } = 20;
    public int InviteTries { get; set; } = 5;
    public double RadiusKm { get; set; } = 6;
    public int OpenAfterSeconds { get; set; } = 90;
    public double OpenRadiusKm { get; set; } = 12;
    public int AlertMinutes { get; set; } = 8;
    public int GiveUpMinutes { get; set; } = 40;
    public int CancelFreeMinutes { get; set; } = 3;
    public decimal CancelFee { get; set; } = 10_000;
    public decimal ReturnPercent { get; set; } = 50;
    public decimal CodFeePercent { get; set; }
    public decimal MaxCod { get; set; } = 10_000_000;
    public decimal MinWithdraw { get; set; } = 50_000;
    public decimal SupportLimit { get; set; } = 200_000;
    public bool NeedPhoto { get; set; } = true;
    /// <summary>Giờ gom chuyến trong ngày, dạng 10:30.</summary>
    public List<string> BatchAt { get; set; } = ["10:30", "15:00"];
    public int BatchStops { get; set; } = 16;
    public int KeepTrackDays { get; set; } = 90;
    public string BankBin { get; set; } = "";
    public string BankAccount { get; set; } = "";
    public string BankHolder { get; set; } = "";
}
/// <summary>Tỷ lệ thuế theo ngày hiệu lực: phần khấu trừ thay tài xế và thuế GTGT trên hoa hồng của công ty.</summary>
public class TaxRate : Entity { public DateOnly From { get; set; } public decimal Vat { get; set; } public decimal Pit { get; set; } public decimal CompanyVat { get; set; } public string Note { get; set; } = ""; }
public class Region : Entity
{
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public double Lat { get; set; }
    public double Lng { get; set; }
    public double RadiusKm { get; set; } = 40;
    public bool IsActive { get; set; } = true;
    /// <summary>Tăng giá tạm thời khi mưa hoặc thiếu xe, tính bằng phần trăm.</summary>
    public decimal SurgePercent { get; set; }
    public DateTimeOffset? SurgeUntil { get; set; }
    public string SurgeNote { get; set; } = "";
}
public class VehicleType : Entity
{
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    /// <summary>Hình vẽ trên bản đồ: moto, trike, van, truck.</summary>
    public string Icon { get; set; } = "moto";
    public decimal MaxKg { get; set; }
    public int LengthCm { get; set; }
    public int WidthCm { get; set; }
    public int HeightCm { get; set; }
    public int MaxStops { get; set; } = 10;
    public decimal CommissionPercent { get; set; } = 20;
    public double SpeedKmh { get; set; } = 24;
    /// <summary>Ghi chú cho khách, ví dụ giờ cấm tải.</summary>
    public string Note { get; set; } = "";
    public int SortOrder { get; set; }
    public bool IsActive { get; set; } = true;
}
/// <summary>Bậc giá: mỗi km cho tới km thứ To; bậc cuối To = 0 nghĩa là không giới hạn.</summary>
public class Tier { public decimal To { get; set; } public decimal Price { get; set; } }
public class Tariff : Entity
{
    public int RegionId { get; set; }
    public int VehicleTypeId { get; set; }
    [JsonIgnore] public VehicleType? VehicleType { get; set; }
    public ServiceKind Service { get; set; }
    public decimal BaseFee { get; set; }
    public decimal BaseKm { get; set; }
    public List<Tier> Tiers { get; set; } = [];
    public decimal StopFee { get; set; }
    public decimal MaxKm { get; set; } = 60;
    public bool IsActive { get; set; } = true;
}
public class Extra : Entity
{
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public ExtraKind Kind { get; set; }
    public decimal Amount { get; set; }
    public List<int> VehicleTypeIds { get; set; } = [];
    /// <summary>Tài xế hưởng trọn, nền tảng không thu chiết khấu trên khoản này (bốc xếp).</summary>
    public bool AllToDriver { get; set; }
    public string Description { get; set; } = "";
    public int SortOrder { get; set; }
    public bool IsActive { get; set; } = true;
}
public class PeakRule : Entity
{
    public string Name { get; set; } = "";
    public int? RegionId { get; set; }
    /// <summary>0 là Chủ nhật; để trống là mọi ngày.</summary>
    public List<int> Days { get; set; } = [];
    public TimeOnly From { get; set; }
    public TimeOnly To { get; set; }
    public decimal Percent { get; set; }
    public bool IsActive { get; set; } = true;
}
public class Voucher : Entity
{
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public decimal Percent { get; set; }
    public decimal Amount { get; set; }
    public decimal MaxDiscount { get; set; }
    public decimal MinFare { get; set; }
    public DateOnly From { get; set; }
    public DateOnly To { get; set; }
    public int MaxUses { get; set; }
    public int PerCustomer { get; set; } = 1;
    public int Used { get; set; }
    public ServiceKind? Service { get; set; }
    public bool FirstOrder { get; set; }
    public bool IsPublic { get; set; }
    public bool IsActive { get; set; } = true;
}

// ---------- Khách, tài xế ----------
public class Customer : Login
{
    public string Phone { get; set; } = "";
    public string Name { get; set; } = "";
    public CustomerKind Kind { get; set; }
    public string Email { get; set; } = "";
    public string Address { get; set; } = "";
    public string TaxCode { get; set; } = "";
    public string InvoiceName { get; set; } = "";
    public string BankBin { get; set; } = "";
    public string BankAccount { get; set; } = "";
    public string BankHolder { get; set; } = "";
    /// <summary>Cho phép ví âm tới mức này: khách doanh nghiệp trả sau.</summary>
    public decimal CreditLimit { get; set; }
    public string Note { get; set; } = "";
    public DateTimeOffset CreatedAt { get; set; }
    [JsonIgnore] public string ApiKeyHash { get; set; } = "";
    public string ApiKeyHint { get; set; } = "";
    /// <summary>Chỉ gửi đẩy tin cần khách xử lý; tin khác vẫn nằm trong hộp thông báo.</summary>
    public bool QuietPush { get; set; }
    public string WebhookUrl { get; set; } = "";
    [JsonIgnore] public string WebhookSecret { get; set; } = "";
}
public class Place : Entity { public int CustomerId { get; set; } public string Label { get; set; } = ""; public string Address { get; set; } = ""; public string Detail { get; set; } = ""; public double Lat { get; set; } public double Lng { get; set; } public string Name { get; set; } = ""; public string Phone { get; set; } = ""; }
public class Driver : Login
{
    public string Code { get; set; } = "";
    public string Phone { get; set; } = "";
    public string FullName { get; set; } = "";
    public int RegionId { get; set; }
    public Region? Region { get; set; }
    public int VehicleTypeId { get; set; }
    public VehicleType? VehicleType { get; set; }
    public string Plate { get; set; } = "";
    public string VehicleName { get; set; } = "";
    public string Address { get; set; } = "";
    public string CitizenId { get; set; } = "";
    public string TaxCode { get; set; } = "";
    public string LicenseNo { get; set; } = "";
    public DateOnly? LicenseExpiry { get; set; }
    public DateOnly? InsuranceExpiry { get; set; }
    /// <summary>Hạn đăng kiểm; xe máy để trống.</summary>
    public DateOnly? InspectionExpiry { get; set; }
    public string BankBin { get; set; } = "";
    public string BankAccount { get; set; } = "";
    public string BankHolder { get; set; } = "";
    public DriverStatus Status { get; set; }
    public string StatusNote { get; set; } = "";
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? ApprovedAt { get; set; }
    public bool Online { get; set; }
    public double? Lat { get; set; }
    public double? Lng { get; set; }
    public double Heading { get; set; }
    public DateTimeOffset? SeenAt { get; set; }
    /// <summary>Tài xế ảo của dữ liệu mẫu, do máy tự lái; hết ảo khi có người đăng nhập app bằng số này.</summary>
    [JsonIgnore] public bool Bot { get; set; }
    public int RatingSum { get; set; }
    public int RatingCount { get; set; }
    [NotMapped] public double Rating => RatingCount == 0 ? 5 : Math.Round((double)RatingSum / RatingCount, 2);
}

// ---------- Đơn, chuyến ----------
public class Order : Entity
{
    public string Code { get; set; } = "";
    public Guid Secret { get; set; } = Guid.NewGuid();
    public int RegionId { get; set; }
    public Region? Region { get; set; }
    public int CustomerId { get; set; }
    public Customer? Customer { get; set; }
    public int VehicleTypeId { get; set; }
    public VehicleType? VehicleType { get; set; }
    public ServiceKind Service { get; set; }
    public OrderStatus Status { get; set; }
    public Source Source { get; set; }
    public int? TripId { get; set; }
    [JsonIgnore] public Trip? Trip { get; set; }
    public string Goods { get; set; } = "";
    public decimal WeightKg { get; set; }
    public string Note { get; set; } = "";
    /// <summary>Người nhận phải đọc mã trong liên kết theo dõi.</summary>
    public bool NeedPin { get; set; }
    public PayBy PayBy { get; set; }

    public int DistanceM { get; set; }
    public int DurationS { get; set; }
    /// <summary>Không gọi được máy chủ bản đồ nên khoảng cách là ước tính.</summary>
    public bool Estimated { get; set; }
    public string Line { get; set; } = "";

    public decimal FareRoad { get; set; }
    public decimal FareStops { get; set; }
    public decimal FareExtras { get; set; }
    public decimal PeakPercent { get; set; }
    public decimal FarePeak { get; set; }
    public decimal ReturnFee { get; set; }
    /// <summary>Tổng cước trước mã giảm giá, chưa gồm cầu đường.</summary>
    public decimal Fare { get; set; }
    public decimal Discount { get; set; }
    public int? VoucherId { get; set; }
    public decimal Tolls { get; set; }
    public decimal CancelFee { get; set; }
    public decimal CodTotal { get; set; }
    /// <summary>Phần cước không tính chiết khấu.</summary>
    public decimal FreeOfCommission { get; set; }
    public decimal CommissionPercent { get; set; }
    public decimal Commission { get; set; }
    public decimal Vat { get; set; }
    public decimal Pit { get; set; }
    /// <summary>Tài xế thực nhận sau chiết khấu và thuế, gồm cả cầu đường.</summary>
    public decimal DriverNet { get; set; }
    /// <summary>Đang giữ trong ví của khách.</summary>
    public decimal Held { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? ScheduledAt { get; set; }
    public DateTimeOffset? SearchAt { get; set; }
    public DateTimeOffset? AssignedAt { get; set; }
    public DateTimeOffset? ArrivedAt { get; set; }
    public DateTimeOffset? PickedAt { get; set; }
    public DateTimeOffset? DoneAt { get; set; }
    public By? CancelBy { get; set; }
    public string CancelReason { get; set; } = "";
    public int? Stars { get; set; }
    public string Review { get; set; } = "";

    public List<Stop> Stops { get; set; } = [];
    public List<OrderExtra> Extras { get; set; } = [];
    public List<TollFee> TollFees { get; set; } = [];
    [NotMapped] public decimal Due => Status == OrderStatus.Cancelled ? CancelFee : Fare + ReturnFee - Discount + Tolls;
    [NotMapped] public Stop Pickup => Stops.First(s => s.Seq == 0);
    [NotMapped] public IEnumerable<Stop> Drops => Stops.Where(s => s.Seq > 0).OrderBy(s => s.Seq);
    [NotMapped] public bool Open => Status is not (OrderStatus.Completed or OrderStatus.Cancelled);
}
public class Stop : Entity
{
    public int OrderId { get; set; }
    /// <summary>0 là điểm lấy hàng.</summary>
    public int Seq { get; set; }
    public string Address { get; set; } = "";
    public string Detail { get; set; } = "";
    public double Lat { get; set; }
    public double Lng { get; set; }
    public string Name { get; set; } = "";
    public string Phone { get; set; } = "";
    public string Note { get; set; } = "";
    /// <summary>Mã đơn bên shop.</summary>
    public string Ref { get; set; } = "";
    public decimal Cod { get; set; }
    public StopStatus Status { get; set; }
    /// <summary>Thứ tự ghé trong chuyến ghép.</summary>
    public int TripSeq { get; set; }
    public string Key { get; set; } = "";
    public string Pin { get; set; } = "";
    public DateTimeOffset? ArrivedAt { get; set; }
    public DateTimeOffset? DoneAt { get; set; }
    public string Receiver { get; set; } = "";
    public string FailReason { get; set; } = "";
    /// <summary>Tài xế đứng cách điểm giao bao nhiêu mét khi bấm giao.</summary>
    public int? OffM { get; set; }
}
public class OrderExtra : Entity { public int OrderId { get; set; } public int ExtraId { get; set; } public string Name { get; set; } = ""; public decimal Amount { get; set; } }
/// <summary>Cầu đường, gửi xe, chờ quá giờ: tài xế khai, khách hoặc nhân viên duyệt.</summary>
public class TollFee : Entity { public int OrderId { get; set; } public string Name { get; set; } = ""; public decimal Amount { get; set; } public FeeStatus Status { get; set; } public DateTimeOffset At { get; set; } }
public class OrderEvent { public long Id { get; set; } public int OrderId { get; set; } public DateTimeOffset At { get; set; } public string Text { get; set; } = ""; public string Who { get; set; } = ""; }
public class Trip : Entity
{
    public string Code { get; set; } = "";
    public int RegionId { get; set; }
    public int VehicleTypeId { get; set; }
    public VehicleType? VehicleType { get; set; }
    public ServiceKind Service { get; set; }
    public TripStatus Status { get; set; }
    public int? DriverId { get; set; }
    public Driver? Driver { get; set; }
    public MatchBy? How { get; set; }
    public decimal WeightKg { get; set; }
    public int DistanceM { get; set; }
    public string Line { get; set; } = "";
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? SearchAt { get; set; }
    public DateTimeOffset? OpenAt { get; set; }
    public DateTimeOffset? AlertAt { get; set; }
    public DateTimeOffset? AssignedAt { get; set; }
    public DateTimeOffset? DoneAt { get; set; }
    /// <summary>Đang giữ trong ví tài xế: tiền thu hộ và phần nền tảng sẽ trừ.</summary>
    public decimal Held { get; set; }
    public List<Order> Orders { get; set; } = [];
    public List<Offer> Offers { get; set; } = [];
}
public class Offer : Entity
{
    public int TripId { get; set; }
    public int DriverId { get; set; }
    public Driver? Driver { get; set; }
    public DateTimeOffset SentAt { get; set; }
    public DateTimeOffset ExpiresAt { get; set; }
    public DateTimeOffset? AnsweredAt { get; set; }
    public Answer? Answer { get; set; }
    public double Km { get; set; }
}
public class TrackPoint { public long Id { get; set; } public int DriverId { get; set; } public int? TripId { get; set; } public DateTimeOffset At { get; set; } public double Lat { get; set; } public double Lng { get; set; } }

// ---------- Sổ ví ----------
/// <summary>Dương là tiền nền tảng nợ chủ ví. Tài khoản ngân hàng ghi âm, nên tổng mọi tài khoản luôn bằng 0.</summary>
public class Account : Entity
{
    public AccountKind Kind { get; set; }
    public int? DriverId { get; set; }
    public Driver? Driver { get; set; }
    public int? CustomerId { get; set; }
    public Customer? Customer { get; set; }
    public decimal Balance { get; set; }
    public decimal Held { get; set; }
    [NotMapped] public decimal Free => Balance - Held;
}
public class Txn { public long Id { get; set; } public DateTimeOffset At { get; set; } public TxnKind Kind { get; set; } public string Memo { get; set; } = ""; public int? OrderId { get; set; } public string OrderCode { get; set; } = ""; public int? UserId { get; set; } public long? ReverseOf { get; set; } public List<Entry> Entries { get; set; } = []; }
public class Entry { public long Id { get; set; } public long TxnId { get; set; } [JsonIgnore] public Txn? Txn { get; set; } public int AccountId { get; set; } public Account? Account { get; set; } public string Label { get; set; } = ""; public decimal Amount { get; set; } public decimal After { get; set; } }
/// <summary>Nạp, rút, trả tiền thu hộ. Kế toán xác nhận thì sổ mới ghi.</summary>
public class CashRequest : Entity
{
    public string Code { get; set; } = "";
    public CashKind Kind { get; set; }
    public CashStatus Status { get; set; }
    public int AccountId { get; set; }
    public Account? Account { get; set; }
    public decimal Amount { get; set; }
    public string BankBin { get; set; } = "";
    public string BankAccount { get; set; } = "";
    public string BankHolder { get; set; } = "";
    public string BankRef { get; set; } = "";
    public string Note { get; set; } = "";
    public DateTimeOffset At { get; set; }
    public DateTimeOffset? DoneAt { get; set; }
    public int? UserId { get; set; }
}

// ---------- Khiếu nại, webhook ----------
public class Ticket : Entity
{
    public string Code { get; set; } = "";
    public TicketKind Kind { get; set; }
    public TicketStatus Status { get; set; }
    public int? OrderId { get; set; }
    public Order? Order { get; set; }
    public int? CustomerId { get; set; }
    public Customer? Customer { get; set; }
    public int? DriverId { get; set; }
    public Driver? Driver { get; set; }
    public int? UserId { get; set; }
    public User? User { get; set; }
    public decimal Refund { get; set; }
    public DateTimeOffset At { get; set; }
    public DateTimeOffset? ClosedAt { get; set; }
    public List<TicketNote> Notes { get; set; } = [];
}
public class TicketNote : Entity { public int TicketId { get; set; } public DateTimeOffset At { get; set; } public By By { get; set; } public string Who { get; set; } = ""; public string Text { get; set; } = ""; /// <summary>Chỉ nhân viên thấy.</summary>
    public bool Inside { get; set; } }
public enum NoticeKind { Offer, Order, Trip, Money, Ticket, Account, Message }
/// <summary>Một thông báo cho một tài xế hoặc một khách; vừa là thư trong hộp, vừa là việc chờ gửi đẩy.</summary>
public class Notice
{
    public long Id { get; set; }
    public int? DriverId { get; set; }
    public int? CustomerId { get; set; }
    public NoticeKind Kind { get; set; }
    public string Title { get; set; } = "";
    public string Body { get; set; } = "";
    public int? OrderId { get; set; }
    public int? TripId { get; set; }
    public int? TicketId { get; set; }
    public DateTimeOffset At { get; set; }
    public DateTimeOffset? ReadAt { get; set; }
    /// <summary>Quá giờ này thì gửi đẩy không còn ích gì.</summary>
    public DateTimeOffset? Until { get; set; }
    public bool Push { get; set; }
    public DateTimeOffset NextAt { get; set; }
    public DateTimeOffset? PushedAt { get; set; }
    public bool Reached { get; set; }
    public int Tries { get; set; }
    public string Error { get; set; } = "";
}
/// <summary>Máy nhận đẩy, nhận diện bằng Firebase Installation ID.</summary>
public class Device { public long Id { get; set; } public string Token { get; set; } = ""; public int? DriverId { get; set; } public int? CustomerId { get; set; } public string Platform { get; set; } = ""; public DateTimeOffset SeenAt { get; set; } }
public class Hook { public long Id { get; set; } public int CustomerId { get; set; } public string Body { get; set; } = ""; public int Tries { get; set; } public DateTimeOffset NextAt { get; set; } public DateTimeOffset? DoneAt { get; set; } public string Error { get; set; } = ""; }
