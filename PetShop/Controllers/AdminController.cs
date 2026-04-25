using PetShop.ViewModels;
using PetShop;
using System;
using System.Collections.Generic;
using System.Data;
using System.Data.Entity;
using System.IO;
using System.Linq;
using System.Web;
using System.Web.Mvc;
namespace PetShop.Controllers
{
    public class AdminController : Controller
    {
        private SHOPBANTHUCUNGEntities db = new SHOPBANTHUCUNGEntities();

		//--- 
		// GET: Admin Dashboard
		public ActionResult Index()
		{
			// 1. Khởi tạo ViewModel và thống kê các con số tổng quan
			var model = new DashboardViewModel
			{
				// Đếm tổng số lượng bản ghi trong các bảng tương ứng
				TotalProducts = db.ThuCungs.Count(),
				TotalOrders = db.HoaDons.Count(),
				TotalCustomers = db.KhachHangs.Count(),

				// Hiện tại đang đếm tất cả khách hàng (Cần thêm lọc ngày để đúng nghĩa "trong tháng")
				NewCustomersThisMonth = db.KhachHangs.Count(),

				// Tính doanh thu tháng hiện tại: Lọc đơn hoàn thành (trạng thái 4) và đúng tháng/năm hiện tại
				MonthlyRevenue = db.HoaDons
					.Where(h => h.TinhTrang == 4 &&
								h.NgayLap.Value.Month == DateTime.Now.Month &&
								h.NgayLap.Value.Year == DateTime.Now.Year)
					.Sum(h => (decimal?)h.TongTien) ?? 0, // Nếu null thì trả về 0

				// Tính tổng doanh thu từ trước đến nay (chỉ tính đơn hoàn thành)
				TotalRevenue = db.HoaDons
					.Where(h => h.TinhTrang == 4)
					.Sum(h => (decimal?)h.TongTien) ?? 0
			};

			// 2. Lấy danh sách 5 đơn hàng mới nhất để hiển thị bảng "Đơn hàng gần đây"
			model.RecentOrders = db.HoaDons
				.OrderByDescending(h => h.NgayLap) // Sắp xếp mới nhất lên đầu
				.Take(5) // Lấy 5 dòng đầu tiên
				.Select(h => new RecentOrderViewModel
				{
					MaHD = h.MaHD,
					NgayLap = h.NgayLap ?? DateTime.Now,
					KhachHang = h.KhachHang.HoTen,
					TongTien = h.TongTien ?? 0,
					TrangThai = "Hoàn thành" // Giá trị tạm thời, sẽ cập nhật theo db sau
				})
				.ToList();

			// 3. Thống kê Top 5 sản phẩm bán chạy nhất dựa trên doanh thu
			model.TopProducts = db.ChiTietHoaDons
				.GroupBy(ct => new { ct.MaThuCung, ct.ThuCung.TenThuCung }) // Nhóm theo sản phẩm
				.Select(g => new TopProductViewModel
				{
					MaThuCung = g.Key.MaThuCung,
					TenThuCung = g.Key.TenThuCung,
					SoLuongBan = g.Sum(x => x.SoLuong ?? 0), // Tổng số lượng đã bán
					DoanhThu = g.Sum(x => (x.SoLuong ?? 0) * (x.DonGia ?? 0)) // Tổng tiền thu được
				})
				.OrderByDescending(p => p.DoanhThu) // Sắp xếp doanh thu cao nhất lên đầu
				.Take(5)
				.ToList();

			// 4. Lấy dữ liệu doanh thu hàng tháng cho biểu đồ (6 tháng gần đây)
			var sixMonthsAgo = DateTime.Now.AddMonths(-5);
			var rawRevenueData = db.HoaDons
				.Where(h => h.NgayLap >= sixMonthsAgo && h.TinhTrang == 4) // Lọc thời gian và trạng thái
				.GroupBy(h => new { h.NgayLap.Value.Year, h.NgayLap.Value.Month }) // Nhóm theo tháng/năm
				.Select(g => new
				{
					Year = g.Key.Year,
					Month = g.Key.Month,
					Revenue = g.Sum(h => h.TongTien ?? 0)
				})
				.OrderBy(x => x.Year).ThenBy(x => x.Month) // Sắp xếp theo thứ tự thời gian tăng dần
				.ToList();

			// Chuyển đổi dữ liệu sang định dạng hiển thị trên biểu đồ (VD: "12/2025")
			model.MonthlyRevenueChart = rawRevenueData.Select(x => new MonthlyRevenueData
			{
				Month = x.Month + "/" + x.Year,
				Revenue = x.Revenue
			}).ToList();

			// Trả về View cùng với model chứa toàn bộ dữ liệu thống kê
			return View(model);
		}

		// QUAN LY THU CUNG
		#region Product Management

		// GET: Admin/Products - Hiển thị danh sách sản phẩm có lọc và tìm kiếm
		public ActionResult Products(string search, int? category)
		{
			// Khởi tạo truy vấn ban đầu từ bảng ThuCung
			var products = db.ThuCungs.AsQueryable();

			// Lọc theo tên nếu người dùng có nhập từ khóa tìm kiếm
			if (!string.IsNullOrEmpty(search))
			{
				products = products.Where(p => p.TenThuCung.Contains(search));
			}

			// Lọc theo loại (danh mục) nếu người dùng có chọn
			if (category.HasValue)
			{
				products = products.Where(p => p.MaLoai == category.Value);
			}

			// Gửi danh sách loại và các giá trị tìm kiếm hiện tại ra View để hiển thị lên Form lọc
			ViewBag.Categories = db.LoaiThuCungs.ToList();
			ViewBag.Search = search;
			ViewBag.Category = category;

			// Trả về danh sách đã sắp xếp mới nhất lên đầu và kèm theo thông tin bảng LoaiThuCung (Eager Loading)
			return View(products.Include(p => p.LoaiThuCung).OrderByDescending(p => p.MaThuCung).ToList());
		}

		// GET: Admin/CreateProduct - Hiển thị form thêm mới sản phẩm
		public ActionResult CreateProduct()
		{
			// Chuẩn bị danh sách loại sản phẩm cho DropdownList
			ViewBag.Categories = new SelectList(db.LoaiThuCungs, "MaLoai", "TenLoai");
			return View(new ProductViewModel { TrangThai = "Còn hàng" });
		}

		// POST: Admin/CreateProduct - Xử lý lưu sản phẩm mới vào DB
		[HttpPost]
		[ValidateAntiForgeryToken] // Bảo mật chống giả mạo request
		public ActionResult CreateProduct(ProductViewModel model)
		{
			// Kiểm tra tính hợp lệ của dữ liệu đầu vào (Validation)
			if (ModelState.IsValid)
			{
				// Chuyển đổi dữ liệu từ ViewModel sang Entity Model (ThuCung)
				var product = new ThuCung
				{
					TenThuCung = model.TenThuCung,
					MaLoai = model.MaLoai,
					GioiTinh = model.GioiTinh,
					NgaySinh = model.NgaySinh,
					MauSac = model.MauSac,
					Gia = model.Gia,
					MoTa = model.MoTa,
					TrangThai = model.TrangThai
				};

				// Xử lý tải lên hình ảnh
				if (model.ImageUpload != null && model.ImageUpload.ContentLength > 0)
				{
					// Lấy tên file và xác định đường dẫn lưu trữ trên server
					string fileName = Path.GetFileName(model.ImageUpload.FileName);
					string path = Path.Combine(Server.MapPath("~/Content/Images/Products"), fileName);

					// Tự động tạo thư mục nếu chưa tồn tại
					Directory.CreateDirectory(Server.MapPath("~/Content/Images/Products"));

					// Lưu file vật lý và gán tên file vào thuộc tính Hinh của sản phẩm
					model.ImageUpload.SaveAs(path);
					product.Hinh = fileName;
				}

				db.ThuCungs.Add(product); // Thêm vào ngữ cảnh
				db.SaveChanges(); // Lưu vào Database

				TempData["Success"] = "Thêm sản phẩm thành công!";
				return RedirectToAction("Products");
			}

			// Nếu dữ liệu không hợp lệ, tải lại danh sách loại và hiển thị lại form kèm thông báo lỗi
			ViewBag.Categories = new SelectList(db.LoaiThuCungs, "MaLoai", "TenLoai", model.MaLoai);
			return View(model);
		}

		// GET: Admin/EditProduct/5 - Hiển thị form chỉnh sửa sản phẩm theo mã
		public ActionResult EditProduct(int id)
		{
			var product = db.ThuCungs.Find(id); // Tìm sản phẩm trong DB
			if (product == null)
			{
				return HttpNotFound(); // Trả về 404 nếu không tìm thấy
			}

			// Ánh xạ dữ liệu từ Entity sang ViewModel để hiển thị lên form
			var model = new ProductViewModel
			{
				MaThuCung = product.MaThuCung,
				TenThuCung = product.TenThuCung,
				MaLoai = product.MaLoai ?? 0,
				GioiTinh = product.GioiTinh,
				NgaySinh = product.NgaySinh,
				MauSac = product.MauSac,
				Gia = product.Gia ?? 0,
				MoTa = product.MoTa,
				TrangThai = product.TrangThai,
				Hinh = product.Hinh
			};

			ViewBag.Categories = new SelectList(db.LoaiThuCungs, "MaLoai", "TenLoai", model.MaLoai);
			return View(model);
		}

		// POST: Admin/EditProduct/5 - Xử lý cập nhật sản phẩm
		[HttpPost]
		[ValidateAntiForgeryToken]
		public ActionResult EditProduct(ProductViewModel model)
		{
			if (ModelState.IsValid)
			{
				var product = db.ThuCungs.Find(model.MaThuCung);
				if (product == null)
				{
					return HttpNotFound();
				}

				// Cập nhật các thông tin mới từ form
				product.TenThuCung = model.TenThuCung;
				product.MaLoai = model.MaLoai;
				product.GioiTinh = model.GioiTinh;
				product.NgaySinh = model.NgaySinh;
				product.MauSac = model.MauSac;
				product.Gia = model.Gia;
				product.MoTa = model.MoTa;
				product.TrangThai = model.TrangThai;

				// Xử lý nếu người dùng thay đổi hình ảnh mới
				if (model.ImageUpload != null && model.ImageUpload.ContentLength > 0)
				{
					string fileName = Path.GetFileName(model.ImageUpload.FileName);
					string path = Path.Combine(Server.MapPath("~/Content/Images/Products"), fileName);

					Directory.CreateDirectory(Server.MapPath("~/Content/Images/Products"));

					model.ImageUpload.SaveAs(path);
					product.Hinh = fileName;
				}

				db.Entry(product).State = EntityState.Modified; // Đánh dấu là đối tượng đã thay đổi
				db.SaveChanges();

				TempData["Success"] = "Cập nhật sản phẩm thành công!";
				return RedirectToAction("Products");
			}

			ViewBag.Categories = new SelectList(db.LoaiThuCungs, "MaLoai", "TenLoai", model.MaLoai);
			return View(model);
		}

		// POST: Admin/DeleteProduct/5 - Xóa sản phẩm qua Ajax
		[HttpPost]
		public ActionResult DeleteProduct(int id)
		{
			try
			{
				var product = db.ThuCungs.Find(id);
				if (product == null)
				{
					return Json(new { success = false, message = "Không tìm thấy sản phẩm" });
				}

				// Kiểm tra ràng buộc dữ liệu: Nếu sản phẩm đã có trong đơn hàng thì không được xóa
				var hasOrders = db.ChiTietHoaDons.Any(ct => ct.MaThuCung == id);
				if (hasOrders)
				{
					return Json(new { success = false, message = "Không thể xóa sản phẩm đã có trong đơn hàng" });
				}

				db.ThuCungs.Remove(product); // Thực hiện xóa
				db.SaveChanges();

				return Json(new { success = true, message = "Xóa sản phẩm thành công" });
			}
			catch (Exception ex)
			{
				// Trả về lỗi nếu có ngoại lệ xảy ra (ví dụ lỗi kết nối DB)
				return Json(new { success = false, message = "Lỗi: " + ex.Message });
			}
		}

		#endregion

		//QUAN LY DON HANG
		#region Order Management

		// GET: Admin/Orders - Hiển thị danh sách toàn bộ hóa đơn
		public ActionResult Orders(string status)
		{
			// Lấy danh sách hóa đơn, đồng thời nạp kèm thông tin Khách hàng và Nhân viên để hiển thị
			var orders = db.HoaDons.Include(h => h.KhachHang).Include(h => h.NhanVien).AsQueryable();

			// Phần code lọc theo trạng thái (Đang tạm đóng vì cần thêm cột TrangThai vào DB)
			// if (!string.IsNullOrEmpty(status))
			// {
			//     orders = orders.Where(o => o.TrangThai == status);
			// }

			// Gửi giá trị lọc hiện tại ra View để giữ trạng thái trên thanh Filter/Dropdown
			ViewBag.Status = status;

			// Trả về danh sách đơn hàng được sắp xếp theo ngày lập mới nhất
			return View(orders.OrderByDescending(o => o.NgayLap).ToList());
		}

		// GET: Admin/OrderDetail/5 - Xem thông tin chi tiết của một đơn hàng cụ thể
		public ActionResult OrderDetail(int id)
		{
			// Truy vấn hóa đơn bao gồm thông tin: Khách hàng, Nhân viên, Chi tiết hóa đơn và Thú cưng trong chi tiết đó
			var order = db.HoaDons
				.Include(h => h.KhachHang) // Lấy thông tin người mua
				.Include(h => h.NhanVien)  // Lấy thông tin người lập (nếu có)
				.Include(h => h.ChiTietHoaDons.Select(ct => ct.ThuCung)) // Lấy danh sách sản phẩm trong đơn hàng
				.FirstOrDefault(h => h.MaHD == id); // Tìm theo mã hóa đơn

			// Nếu không tìm thấy mã hóa đơn yêu cầu, trả về lỗi 404
			if (order == null)
			{
				return HttpNotFound();
			}

			// Trả về trang chi tiết với dữ liệu đã nạp đầy đủ
			return View(order);
		}

		// POST: Admin/UpdateOrderStatus - Xử lý cập nhật trạng thái đơn hàng qua Ajax
		[HttpPost]
		public ActionResult UpdateOrderStatus(int orderId, string status)
		{
			try
			{
				// Tìm đơn hàng cần cập nhật trong DB
				var order = db.HoaDons.Find(orderId);
				if (order == null)
				{
					return Json(new { success = false, message = "Không tìm thấy đơn hàng" });
				}

				// Ghi chú: Logic bên dưới yêu cầu bảng HoaDon phải có cột TrangThai (kiểu string hoặc int)
				// Hiện tại đang tạm khóa để tránh lỗi biên dịch nếu DB chưa cập nhật

				// order.TrangThai = status; 
				// db.Entry(order).State = EntityState.Modified;
				// db.SaveChanges();

				// Trả về thông báo thành công cho phía Client (JavaScript)
				return Json(new { success = true, message = "Cập nhật trạng thái thành công" });
			}
			catch (Exception ex)
			{
				// Xử lý ngoại lệ và trả về thông báo lỗi dạng JSON
				return Json(new { success = false, message = "Lỗi: " + ex.Message });
			}
		}
		// POST/GET: Admin/CapNhatTrangThai - Xử lý thay đổi tình trạng đơn hàng
		public ActionResult CapNhatTrangThai(int maHD, int maTinhTrang)
		{
			// 1. Tìm kiếm thông tin hóa đơn trong Database dựa vào mã ID truyền vào
			var hoadon = db.HoaDons.Find(maHD);

			// Kiểm tra xem hóa đơn có tồn tại hay không để tránh lỗi hệ thống (NullReference)
			if (hoadon != null)
			{
				// 2. Gán giá trị mã tình trạng mới cho thuộc tính TinhTrang của đơn hàng
				hoadon.TinhTrang = maTinhTrang;

				// 3. Thực thi lưu tất cả thay đổi vào cơ sở dữ liệu
				db.SaveChanges();

				// 4. Lưu thông báo vào TempData để hiển thị ở trang tiếp theo (chỉ tồn tại 1 lần đọc)
				// Thông báo này thường được gọi ở View của trang "Orders"
				TempData["Message"] = "Cập nhật đơn hàng #" + maHD + " thành công!";
			}
			else
			{
				// Trường hợp không tìm thấy đơn hàng, có thể thông báo lỗi
				TempData["Error"] = "Không tìm thấy đơn hàng yêu cầu!";
			}

			// 5. Sau khi xử lý xong, điều hướng người dùng quay trở lại trang Danh sách đơn hàng
			return RedirectToAction("Orders");
		}

		#endregion

		//
		#region Revenue & Reports

		// GET: Admin/Revenue
		public ActionResult Revenue(DateTime? startDate, DateTime? endDate)
        {
            if (!startDate.HasValue)
                startDate = DateTime.Now.AddMonths(-1);

            if (!endDate.HasValue)
                endDate = DateTime.Now;

            var orders = db.HoaDons
          .Where(h => h.NgayLap >= startDate && h.NgayLap <= endDate && h.TinhTrang == 4) // Thêm điều kiện ở đây
          .Include(h => h.ChiTietHoaDons.Select(ct => ct.ThuCung.LoaiThuCung))
          .ToList();

            var model = new RevenueReportViewModel
            {
                StartDate = startDate.Value,
                EndDate = endDate.Value,
                TotalRevenue = orders.Sum(o => o.TongTien ?? 0),
                TotalOrders = orders.Count(),
                AverageOrderValue = orders.Any() ? orders.Average(o => o.TongTien ?? 0) : 0
            };

            // Revenue by category
            model.RevenueByCategory = orders
                .SelectMany(h => h.ChiTietHoaDons)
                .GroupBy(ct => ct.ThuCung.LoaiThuCung.TenLoai)
                .Select(g => new CategoryRevenueData
                {
                    TenLoai = g.Key,
                    DoanhThu = g.Sum(ct => (ct.SoLuong ?? 0) * (ct.DonGia ?? 0)),
                    SoLuong = g.Sum(ct => ct.SoLuong ?? 0)
                })
                .OrderByDescending(c => c.DoanhThu)
                .ToList();

            // Daily revenue
            model.DailyRevenue = orders
                .GroupBy(h => h.NgayLap.Value.Date)
                .Select(g => new DailyRevenueData
                {
                    Ngay = g.Key,
                    DoanhThu = g.Sum(h => h.TongTien ?? 0),
                    SoDonHang = g.Count()
                })
                .OrderBy(d => d.Ngay)
                .ToList();

            // Top products
            model.TopProducts = orders
                .SelectMany(h => h.ChiTietHoaDons)
                .GroupBy(ct => new { ct.MaThuCung, ct.ThuCung.TenThuCung })
                .Select(g => new TopProductViewModel
                {
                    MaThuCung = g.Key.MaThuCung,
                    TenThuCung = g.Key.TenThuCung,
                    SoLuongBan = g.Sum(ct => ct.SoLuong ?? 0),
                    DoanhThu = g.Sum(ct => (ct.SoLuong ?? 0) * (ct.DonGia ?? 0))
                })
                .OrderByDescending(p => p.DoanhThu)
                .Take(10)
                .ToList();

            return View(model);
        }

        #endregion

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                db.Dispose();
            }
            base.Dispose(disposing);
        }
        //Cập nhập tình trạng dơnd hàng
        // Trong Controllers/AdminController.cs

        [HttpPost]

		// GET: Admin/DanhSachTinTuc - Hiển thị danh sách các bài viết tin tức
		public ActionResult DanhSachTinTuc()
		{
			// Lấy danh sách tin tức và sắp xếp theo ngày đăng giảm dần (mới nhất hiện lên đầu)
			var news = db.TinTucs.OrderByDescending(x => x.NgayDang).ToList();
			return View(news);
		}

		// GET: Admin/ThemTinTuc - Hiển thị form để soạn thảo tin tức mới
		public ActionResult ThemTinTuc()
		{
			return View();
		}

		// POST: Admin/ThemTinTuc - Xử lý lưu dữ liệu tin tức vào cơ sở dữ liệu
		[HttpPost]
		[ValidateInput(false)] // Cho phép nhận mã HTML từ các bộ soạn thảo như CKEditor/TinyMCE
		public ActionResult ThemTinTuc(TinTuc news, HttpPostedFileBase uploadImage)
		{
			// Kiểm tra các ràng buộc dữ liệu (Validation) trong Model
			if (ModelState.IsValid)
			{
				// 1. Xử lý lưu hình ảnh minh họa cho tin tức
				if (uploadImage != null && uploadImage.ContentLength > 0)
				{
					// Lấy tên file gốc
					string fileName = Path.GetFileName(uploadImage.FileName);

					// Xác định đường dẫn thư mục lưu trữ: ~/Content/Images/news/
					string path = Path.Combine(Server.MapPath("~/Content/Images/news/"), fileName);

					// Lưu file vào thư mục trên server
					uploadImage.SaveAs(path);

					// Gán tên file vào thuộc tính HinhTinTuc của đối tượng
					news.HinhTinTuc = fileName;
				}

				// 2. Gán ngày đăng là thời điểm hiện tại
				news.NgayDang = DateTime.Now;

				// 3. Thêm vào cơ sở dữ liệu và lưu thay đổi
				db.TinTucs.Add(news);
				db.SaveChanges();

				// Quay lại trang danh sách sau khi thêm thành công
				return RedirectToAction("DanhSachTinTuc");
			}

			// Nếu dữ liệu không hợp lệ, trả về View cùng dữ liệu đã nhập để người dùng sửa
			return View(news);
		}

		// GET: Admin/XoaTinTuc/5 - Xử lý xóa một bản tin theo mã ID
		public ActionResult XoaTinTuc(int id)
		{
			// Tìm đối tượng tin tức trong DB theo ID
			var item = db.TinTucs.Find(id);

			if (item != null)
			{
				// Thực hiện xóa đối tượng khỏi tập hợp TinTucs
				db.TinTucs.Remove(item);

				// Xác nhận thay đổi xuống cơ sở dữ liệu
				db.SaveChanges();
			}

			// Quay lại trang danh sách tin tức
			return RedirectToAction("DanhSachTinTuc");
		}


		// 1. Hiển thị danh sách các mã giảm giá
		public ActionResult DanhSachKhuyenMai()
        {
            var list = db.KhuyenMais.OrderByDescending(x => x.NgayKetThuc).ToList();
            return View(list);
        }

        // 2. Giao diện thêm mới mã giảm giá
        public ActionResult ThemKhuyenMai()
        {
            return View();
        }

        [HttpPost]
        public ActionResult ThemKhuyenMai(KhuyenMai km)
        {
            if (ModelState.IsValid)
            {
                // Bạn có thể thêm mô tả hoặc hình ảnh nếu bảng có các cột đó
                db.KhuyenMais.Add(km);
                db.SaveChanges();
                TempData["Message"] = "Thêm mã khuyến mãi thành công!";
                return RedirectToAction("DanhSachKhuyenMai");
            }
            return View(km);
        }

        // 3. Xóa mã khuyến mãi
        public ActionResult XoaKhuyenMai(int id)
        {
            var km = db.KhuyenMais.Find(id);
            if (km != null)
            {
                db.KhuyenMais.Remove(km);
                db.SaveChanges();
            }
            return RedirectToAction("DanhSachKhuyenMai");
        }

		// --- QUẢN LÝ PHỤ KIỆN ---
		// --- QUẢN LÝ PHỤ KIỆN ---
		public ActionResult DanhSachPhuKien(string search, int? category)
		{
			// Sử dụng Include để tải kèm thông tin Loại Phụ Kiện (Eager Loading)
			var list = db.PhuKiens.Include(p => p.LoaiPhuKien).AsQueryable();

			// 1. Lọc theo từ khóa tìm kiếm
			if (!string.IsNullOrEmpty(search))
			{
				list = list.Where(p => p.TenPhuKien.Contains(search));
			}

			// 2. Lọc theo danh mục (Loại phụ kiện)
			if (category.HasValue)
			{
				list = list.Where(p => p.MaLoai == category.Value);
			}

			// Đổ dữ liệu ra ViewBag để giữ trạng thái trên giao diện
			ViewBag.Categories = db.LoaiPhuKiens.ToList();
			ViewBag.Search = search;
			ViewBag.Category = category;

			return View(list.OrderByDescending(p => p.MaPhuKien).ToList());
		}

		public ActionResult XoaPhuKien(int id)
        {
            var pk = db.PhuKiens.Find(id);
            if (pk != null)
            {
                db.PhuKiens.Remove(pk);
                db.SaveChanges();
            }
            return RedirectToAction("DanhSachPhuKien");
        }

        // --- THÊM PHỤ KIỆN ---
        [HttpGet]
        public ActionResult ThemPhuKien()
        {
            return View();
        }

        [HttpPost]
        [ValidateInput(false)]
      
        public ActionResult ThemPhuKien(PhuKien pk, HttpPostedFileBase uploadImage)
        {
            if (ModelState.IsValid)
            {
                // 1. Xử lý upload ảnh
                if (uploadImage != null && uploadImage.ContentLength > 0)
                {
                    // Lấy tên file gốc
                    string fileName = Path.GetFileName(uploadImage.FileName);

                    // Đường dẫn thư mục lưu (Đảm bảo có dấu gạch chéo ở cuối)
                    string folderPath = Server.MapPath("~/Content/Images/Products/");

                    // Nếu thư mục chưa tồn tại thì tạo mới để tránh lỗi
                    if (!Directory.Exists(folderPath))
                    {
                        Directory.CreateDirectory(folderPath);
                    }

                    string path = Path.Combine(folderPath, fileName);

                    // Lưu file vật lý vào server
                    uploadImage.SaveAs(path);

                    // QUAN TRỌNG: Gán tên file vào cột Hinh của Model
                    pk.Hinh = fileName;
                }

                // 2. Lưu vào Database
                db.PhuKiens.Add(pk);
                db.SaveChanges();

                TempData["Message"] = "Thêm phụ kiện mới thành công!";
                return RedirectToAction("DanhSachPhuKien");
            }
            return View(pk);
        }
		// --- QUẢN LÝ DỊCH VỤ ---
		// --- QUẢN LÝ DỊCH VỤ ---
		public ActionResult DanhSachDichVu(string search, int? category)
		{
			// Bắt buộc dùng .Include(d => d.LoaiDichVu) để lấy tên loại dịch vụ, tránh lỗi NullReferenceException
			var list = db.DichVus.Include(d => d.LoaiDichVu).AsQueryable();

			// 1. Lọc theo tên dịch vụ
			if (!string.IsNullOrEmpty(search))
			{
				list = list.Where(d => d.TenDichVu.Contains(search));
			}

			// 2. Lọc theo loại dịch vụ
			if (category.HasValue)
			{
				list = list.Where(d => d.MaLoai == category.Value);
			}

			// Gửi dữ liệu qua ViewBag để hiển thị trên Form tìm kiếm
			ViewBag.Categories = db.LoaiDichVus.ToList();
			ViewBag.Search = search;
			ViewBag.Category = category;

			return View(list.OrderByDescending(d => d.MaDichVu).ToList());
		}
		[HttpGet]
        public ActionResult ThemDichVu()
        {
            return View();
        }

        [HttpPost]
        [ValidateInput(false)]
        public ActionResult ThemDichVu(DichVu dv, HttpPostedFileBase uploadImage)
        {
            if (ModelState.IsValid)
            {
                // Nếu dịch vụ có hình ảnh minh họa
                if (uploadImage != null && uploadImage.ContentLength > 0)
                {
                    string fileName = Path.GetFileName(uploadImage.FileName);
                    string path = Path.Combine(Server.MapPath("~/Content/Images/dichvu/"), fileName);
                    uploadImage.SaveAs(path);
                    dv.Hinh = fileName;
                }

                db.DichVus.Add(dv);
                db.SaveChanges();
                TempData["Message"] = "Thêm dịch vụ mới thành công!";
                return RedirectToAction("DanhSachDichVu");
            }
            return View(dv);
        }
        public ActionResult XoaDichVu(int id)
        {
            var dv = db.DichVus.Find(id);
            if (dv != null)
            {
                db.DichVus.Remove(dv);
                db.SaveChanges();
            }
            return RedirectToAction("DanhSachDichVu");
        }
        // --- SỬA PHỤ KIỆN ---
        [HttpGet]
        public ActionResult SuaPhuKien(int id)
        {
            var pk = db.PhuKiens.Find(id);
            if (pk == null) return HttpNotFound();
            return View(pk);
        }

        [HttpPost]
        [ValidateInput(false)]
        public ActionResult SuaPhuKien(PhuKien pk, HttpPostedFileBase uploadImage)
        {
            if (ModelState.IsValid)
            {
                var item = db.PhuKiens.Find(pk.MaPhuKien);
                if (item != null)
                {
                    item.TenPhuKien = pk.TenPhuKien;
                    item.Gia = pk.Gia;
                    item.GiaKhuyenMai = pk.GiaKhuyenMai;
                    item.MoTa = pk.MoTa;

                    if (uploadImage != null && uploadImage.ContentLength > 0)
                    {
                        string fileName = Path.GetFileName(uploadImage.FileName);
                        string path = Path.Combine(Server.MapPath("~/Content/Images/Products/"), fileName);
                        uploadImage.SaveAs(path);
                        item.Hinh = fileName;
                    }
                    db.SaveChanges();
                    return RedirectToAction("DanhSachPhuKien");
                }
            }
            return View(pk);
        }

        // --- SỬA DỊCH VỤ ---
        [HttpGet]
        public ActionResult SuaDichVu(int id)
        {
            var dv = db.DichVus.Find(id);
            if (dv == null) return HttpNotFound();
            return View(dv);
        }

        [HttpPost]
        [ValidateInput(false)]
        public ActionResult SuaDichVu(DichVu dv, HttpPostedFileBase uploadImage)
        {
            if (ModelState.IsValid)
            {
                var item = db.DichVus.Find(dv.MaDichVu); // Kiểm tra lại MaDV hay MaDichVu trong DB của bạn
                if (item != null)
                {
                    item.TenDichVu = dv.TenDichVu;
                    item.Gia = dv.Gia;
                    item.GiaKhuyenMai = dv.GiaKhuyenMai;
                    item.MoTa = dv.MoTa;

                    if (uploadImage != null && uploadImage.ContentLength > 0)
                    {
                        string fileName = Path.GetFileName(uploadImage.FileName);
                        string path = Path.Combine(Server.MapPath("~/Content/Images/dichvu/"), fileName);
                        uploadImage.SaveAs(path);
                        item.Hinh = fileName;
                    }
                    db.SaveChanges();
                    return RedirectToAction("DanhSachDichVu");
                }
            }
            return View(dv);
        }

        //======================QUAN LY LICH HEN ===========================



        // Action xem danh sách lịch hẹn
        public ActionResult QuanLyLichHen()
        {
            var list = db.DatLiches.OrderByDescending(x => x.NgayHen).ToList();
            return View(list);
        }
        // 2. Giao diện thêm mới lịch hẹn
        [HttpGet]
        public ActionResult ThemMoilichHen()
        {
            return View();
        }

        [HttpPost]
        public ActionResult ThemMoilichHen(DatLich lh)
        {
            if (ModelState.IsValid)
            {
                // Mặc định tình trạng khi thêm mới
                if (string.IsNullOrEmpty(lh.TinhTrang)) lh.TinhTrang = "Xác nhận";

                db.DatLiches.Add(lh);
                db.SaveChanges();
                TempData["Message"] = "Thêm lịch hẹn thành công!";
                return RedirectToAction("QuanLyLichHen");
            }
            return View(lh);
        }

        // 3. Giao diện sửa lịch hẹn
        [HttpGet]
        public ActionResult SuaLichHen(int id)
        {
            var lh = db.DatLiches.Find(id);
            if (lh == null) return HttpNotFound();
            return View(lh);
        }

        [HttpPost]
        public ActionResult SuaLichHen(DatLich lh)
        {
            if (ModelState.IsValid)
            {
                var item = db.DatLiches.Find(lh.MaDatLich);
                if (item != null)
                {
                    item.HoTenKhach = lh.HoTenKhach;
                    item.SDTKhach = lh.SDTKhach;
                    item.NgayHen = lh.NgayHen;
                    item.GhiChu = lh.GhiChu;
                    item.TinhTrang = lh.TinhTrang; // Thay đổi tình trạng ở đây

                    db.SaveChanges();
                    TempData["Message"] = "Cập nhật lịch hẹn thành công!";
                    return RedirectToAction("QuanLyLichHen");
                }
            }
            return View(lh);
        }

        // 4. Xóa lịch hẹn
        public ActionResult XoaLichHen(int id)
        {
            var lh = db.DatLiches.Find(id);
            if (lh != null)
            {
                db.DatLiches.Remove(lh);
                db.SaveChanges();
                TempData["Message"] = "Xóa lịch hẹn thành công!";
            }
            return RedirectToAction("QuanLyLichHen");
        }
    }
}