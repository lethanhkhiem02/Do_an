using Do_an_co_so.Data;
using Do_an_co_so.Models;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.SignalR;
using System;
using System.Threading.Tasks;

namespace Do_an_co_so.Hubs
{
    // Chấp nhận đồng thời Cookie của Web (Identity) và JWT của App di động (Flutter)
    // để Context.UserIdentifier luôn ánh xạ đúng AppUser.Id cho mọi vai trò (SinhVien, ChuTro, Admin).
    [Authorize(AuthenticationSchemes = "Identity.Application," + JwtBearerDefaults.AuthenticationScheme)]
    public class ChatHub : Hub
    {
        private readonly ApplicationDbContext _context;

        public ChatHub(ApplicationDbContext context)
        {
            _context = context;
        }

        // =========================================================================
        // 1. HÀM DÀNH CHO CHAT TỔNG (GLOBAL CHAT)
        // =========================================================================
        public async Task SendGlobalMessage(string userId, string userName, string messageType, string messageContent)
        {
            var actualUserId = Context.UserIdentifier;
            if (string.IsNullOrEmpty(actualUserId))
                throw new HubException("Bạn cần đăng nhập để gửi tin nhắn.");

            var user = await _context.Users.FindAsync(actualUserId);
            if (user == null || user.TrangThaiKhoa)
                throw new HubException("Tài khoản của bạn đã bị khóa, không thể gửi tin nhắn.");

            var trimmed = messageContent?.Trim() ?? string.Empty;
            if (string.IsNullOrEmpty(trimmed)) return;

            var normalizedType = string.Equals(messageType, "image", StringComparison.OrdinalIgnoreCase)
                ? "image"
                : "text";

            // Lấy tên hiển thị từ hồ sơ đã xác thực thay vì tin chuỗi client gửi lên
            var displayName = !string.IsNullOrWhiteSpace(user.HoTen)
                ? user.HoTen
                : (user.UserName?.Split('@')[0] ?? "Ẩn danh");

            var msg = new Message
            {
                SenderId = actualUserId,
                ReceiverId = actualUserId,
                Content = $"[GLOBAL_{normalizedType.ToUpperInvariant()}]: {trimmed}",
                Timestamp = DateTime.Now
            };

            _context.Messages.Add(msg);
            await _context.SaveChangesAsync();

            var data = new
            {
                User = displayName,
                Type = normalizedType,
                Content = trimmed,
                Time = msg.Timestamp.ToString("HH:mm")
            };
            await Clients.All.SendAsync("ReceiveGlobalMessage", data);
        }

        // =========================================================================
        // 2. CÁC HÀM DÀNH CHO CHAT RIÊNG (PRIVATE CHAT 1-1)
        // =========================================================================
        public async Task SendPrivateMessage(string senderId, string receiverId, string message)
        {
            var actualSenderId = Context.UserIdentifier;
            if (string.IsNullOrEmpty(actualSenderId))
                throw new HubException("Bạn cần đăng nhập để gửi tin nhắn.");

            var sender = await _context.Users.FindAsync(actualSenderId);
            if (sender == null || sender.TrangThaiKhoa)
                throw new HubException("Tài khoản của bạn đã bị khóa, không thể gửi tin nhắn.");

            if (string.IsNullOrWhiteSpace(receiverId))
                throw new HubException("Thiếu thông tin người nhận.");

            var trimmed = message?.Trim() ?? string.Empty;
            if (string.IsNullOrEmpty(trimmed)) return;

            var receiver = await _context.Users.FindAsync(receiverId);
            if (receiver == null)
                throw new HubException("Không tìm thấy người nhận.");

            var msg = new Message
            {
                SenderId = actualSenderId,
                ReceiverId = receiverId,
                Content = trimmed,
                Timestamp = DateTime.Now
            };

            _context.Messages.Add(msg);
            await _context.SaveChangesAsync();

            var time = msg.Timestamp.ToString("HH:mm");

            // Gửi tin nhắn thẳng tới người nhận (tránh gửi lặp khi tự nhắn chính mình)
            await Clients.User(receiverId).SendAsync("ReceivePrivateMessage", actualSenderId, trimmed, time);
            if (!string.Equals(receiverId, actualSenderId, StringComparison.Ordinal))
            {
                await Clients.Caller.SendAsync("ReceivePrivateMessage", actualSenderId, trimmed, time);
            }
        }

        public async Task SendTypingState(string senderId, string receiverId, bool isTyping)
        {
            var actualSenderId = Context.UserIdentifier;
            if (string.IsNullOrEmpty(actualSenderId) || string.IsNullOrWhiteSpace(receiverId)) return;

            var sender = await _context.Users.FindAsync(actualSenderId);
            if (sender == null || sender.TrangThaiKhoa) return;

            await Clients.User(receiverId).SendAsync("ReceiveTypingState", actualSenderId, isTyping);
        }
    }
}
