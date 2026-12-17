using Microsoft.AspNetCore.Mvc;

namespace Rabbent.Api.Controllers;

public class PagesController : Controller
{
    private readonly IConfiguration _configuration;

    public PagesController(IConfiguration configuration)
    {
        _configuration = configuration;
    }

    [HttpGet("")]
    public IActionResult Home()
    {
        return View("~/Views/Home/Index.cshtml");
    }

    [HttpGet("shop")]
    [HttpGet("products")]
    public IActionResult Shop()
    {
        return View("~/Views/Shop/Index.cshtml");
    }

    [HttpGet("product/{id:int}")]
    public IActionResult Product(int id)
    {
        ViewBag.ProductId = id;
        return View("~/Views/Product/Details.cshtml");
    }

    [HttpGet("cart")]
    public IActionResult Cart()
    {
        return View("~/Views/Cart/Index.cshtml");
    }

    [HttpGet("wishlist")]
    public IActionResult Wishlist()
    {
        return View("~/Views/Wishlist/Index.cshtml");
    }

    [HttpGet("login")]
    public IActionResult Login()
    {
        return View("~/Views/Account/Login.cshtml");
    }

    [HttpGet("register")]
    public IActionResult Register()
    {
        return View("~/Views/Account/Register.cshtml");
    }

    [HttpGet("checkout")]
    public IActionResult Checkout()
    {
        ViewBag.GoogleMapsKey = _configuration["GoogleMaps:ApiKey"] ?? string.Empty;
        return View("~/Views/Checkout/Index.cshtml");
    }

    [HttpGet("order-confirmation/{id:int}")]
    public IActionResult OrderConfirmation(int id)
    {
        ViewBag.OrderId = id;
        return View("~/Views/Order/Confirmation.cshtml");
    }

    [HttpGet("profile")]
    public IActionResult Profile()
    {
        return View("~/Views/Profile/Index.cshtml");
    }

    [HttpGet("admin")]
    public IActionResult AdminDashboard()
    {
        return View("~/Views/Admin/Dashboard.cshtml");
    }

    [HttpGet("admin/products")]
    public IActionResult AdminProducts()
    {
        return View("~/Views/Admin/Products.cshtml");
    }

    [HttpGet("admin/categories")]
    public IActionResult AdminCategories()
    {
        return View("~/Views/Admin/Categories.cshtml");
    }

    [HttpGet("admin/customers")]
    public IActionResult AdminCustomers()
    {
        return View("~/Views/Admin/Customers.cshtml");
    }

    [HttpGet("admin/orders")]
    public IActionResult AdminOrders()
    {
        return View("~/Views/Admin/Orders.cshtml");
    }

    [HttpGet("admin/inventory")]
    public IActionResult AdminInventory()
    {
        return View("~/Views/Admin/Inventory.cshtml");
    }

    [HttpGet("admin/coupons")]
    public IActionResult AdminCoupons()
    {
        return View("~/Views/Admin/Coupons.cshtml");
    }

    [HttpGet("admin/banners")]
    public IActionResult AdminBanners()
    {
        return View("~/Views/Admin/Banners.cshtml");
    }

    [HttpGet("admin/reviews")]
    public IActionResult AdminReviews()
    {
        return View("~/Views/Admin/Reviews.cshtml");
    }
}
