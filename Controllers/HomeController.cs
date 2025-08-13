using Microsoft.AspNetCore.Mvc;

namespace AzureAIChatbot.Controllers
{
    public class HomeController : Controller
    {
        public IActionResult Index()
        {
            return View();
        }
    }
}