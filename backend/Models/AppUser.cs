using Microsoft.AspNetCore.Identity;
using System;
using System.ComponentModel.DataAnnotations;

namespace Do_an_co_so.Models
{
    public class AppUser : IdentityUser
    {
        public string HoTen { get; set; }
        public string? Avatar { get; set; }
        public DateTime? NgaySinh { get; set; }
        public string? DiaChi { get; set; }

        [Display(Name = "Số dư ví")]
        public decimal SoDu { get; set; } = 0;

        [Display(Name = "Trạng thái khóa")]
        public bool TrangThaiKhoa { get; set; } = false;
    }
}