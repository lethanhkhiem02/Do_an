using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Do_an_co_so.Data;
using Do_an_co_so.Models;
using Microsoft.EntityFrameworkCore;

namespace Do_an_co_so.Services
{
    /// <summary>
    /// Danh sách bài đăng mà từng sinh viên theo dõi, và việc báo cho cả danh sách đó
    /// khi bài đăng có lại slot trống. Controller chỉ gọi vào đây, không tự Cộng thêm
    /// bản ghi hay tự ghi ThongBao, để web và app dùng đúng một luồng nghiệp vụ.
    /// </summary>
    public class TheoDoiPhongTroService
    {
        private readonly ApplicationDbContext _db;
        private readonly ThongBaoService _thongBao;

        public TheoDoiPhongTroService(ApplicationDbContext db, ThongBaoService thongBao)
        {
            _db = db;
            _thongBao = thongBao;
        }

        /// <summary>Thêm theo dõi; trả false nếu đã theo dõi từ trước (không ghi trùng).</summary>
        public async Task<bool> TheoDoiAsync(int phongTroId, string nguoiDungId)
        {
            if (string.IsNullOrEmpty(nguoiDungId)) return false;
            if (!await _db.PhongTro.AnyAsync(p => p.Id == phongTroId)) return false;

            var daCo = await _db.TheoDoiPhongTros.AnyAsync(t =>
                t.PhongTroId == phongTroId && t.NguoiDungId == nguoiDungId);
            if (daCo) return false;

            _db.TheoDoiPhongTros.Add(new TheoDoiPhongTro
            {
                PhongTroId = phongTroId,
                NguoiDungId = nguoiDungId,
                NgayTao = DateTime.Now
            });
            await _db.SaveChangesAsync();
            return true;
        }

        /// <summary>Bỏ theo dõi; trả true nếu thực sự có một bản ghi bị xóa.</summary>
        public async Task<bool> BoTheoDoiAsync(int phongTroId, string nguoiDungId)
        {
            var ghi = await _db.TheoDoiPhongTros.FirstOrDefaultAsync(t =>
                t.PhongTroId == phongTroId && t.NguoiDungId == nguoiDungId);
            if (ghi == null) return false;

            _db.TheoDoiPhongTros.Remove(ghi);
            await _db.SaveChangesAsync();
            return true;
        }

        public async Task<bool> DaTheoDoiAsync(int phongTroId, string? nguoiDungId)
            => !string.IsNullOrEmpty(nguoiDungId) && await _db.TheoDoiPhongTros.AnyAsync(t =>
                t.PhongTroId == phongTroId && t.NguoiDungId == nguoiDungId);

        /// Tập id phòng mà người đang gọi đang theo dõi, dùng cho danh sách để không
        /// phải truy vấn theo dõi từng dòng một.
        public async Task<HashSet<int>> CacPhongDangTheoDoiAsync(string? nguoiDungId, IEnumerable<int> phongTroIds)
        {
            if (string.IsNullOrEmpty(nguoiDungId)) return new HashSet<int>();

            var ids = phongTroIds.Distinct().ToList();
            var ketQua = await _db.TheoDoiPhongTros
                .Where(t => t.NguoiDungId == nguoiDungId && ids.Contains(t.PhongTroId))
                .Select(t => t.PhongTroId)
                .ToListAsync();
            return ketQua.ToHashSet();
        }

        /// Bài đăng đang theo dõi, mới bấm theo dõi trước; kèm chủ trọ để màn danh
        /// sách hiển thị được tên chủ mà không phải truy vấn thêm.
        /// Include từ phía bản ghi theo dõi chứ không Select rồi Include, vì Select làm
        /// mất khả năng nạp chuỗi điều hướng kèm theo.
        public async Task<List<PhongTro>> DanhSachPhongTheoDoiAsync(string nguoiDungId)
        {
            var theoDoi = await _db.TheoDoiPhongTros
                .Where(t => t.NguoiDungId == nguoiDungId)
                .OrderByDescending(t => t.NgayTao)
                .Include(t => t.PhongTro)
                .ThenInclude(p => p.ChuTro)
                .ToListAsync();

            return theoDoi.Select(t => t.PhongTro).ToList();
        }

        /// <summary>
        /// Báo cho những người đang theo dõi rằng bài đăng vừa có slot trống.
        /// Chỉ bắn khi trạng thái thật sự là còn slot, nên các luồng hủy cọc / hết hạn cọc /
        /// mở lại phòng đều gọi vô điều kiện mà không lo báo khống.
        /// </summary>
        public async Task<int> BaoCoiKhiCoSlotAsync(PhongTro phong, string? tacNhanId = null)
        {
            if (phong == null || !PhongSlot.ConSlot(phong)) return 0;

            var nguoiTheoDoi = await _db.TheoDoiPhongTros
                .Where(t => t.PhongTroId == phong.Id)
                .Select(t => t.NguoiDungId)
                .Distinct()
                .ToListAsync();

            foreach (var nguoiNhan in nguoiTheoDoi)
                await _thongBao.GhiAsync(nguoiNhan, ThongBao.LoaiPhongConSlot, tacNhanId, maPhongTro: phong.Id);

            return nguoiTheoDoi.Count;
        }
    }
}
