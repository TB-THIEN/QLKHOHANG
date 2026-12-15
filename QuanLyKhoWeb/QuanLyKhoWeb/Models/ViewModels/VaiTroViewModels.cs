using QuanLyKhoWeb.Models.PhanQuyen;
using System.ComponentModel.DataAnnotations;

namespace QuanLyKhoWeb.Models.ViewModels
{
    public class TaoVaiTroVm
    {
        [Required(ErrorMessage = "Vui lòng nhập tên vai trò.")]
        [StringLength(100, ErrorMessage = "Tên vai trò tối đa 100 ký tự.")]
        public string TenVaiTro { get; set; } = string.Empty;

        public bool CoQuyenHuyDon { get; set; }
        public bool GiaoHang { get; set; }
    }

    public class SuaVaiTroVm
    {
        public VaiTroPhanQuyen VaiTro { get; set; } = new();
        public List<ChucNangPhanQuyen> ChucNangs { get; set; } = new();
    }
}
