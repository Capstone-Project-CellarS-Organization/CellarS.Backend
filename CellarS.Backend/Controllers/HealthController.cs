using Microsoft.AspNetCore.Mvc;
using System.Threading.Tasks;
using CellarS.Backend.Data;
using Microsoft.EntityFrameworkCore;

namespace CellarS.Backend.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    public class HealthController : ControllerBase
    {
        private readonly AppDbContext _db;

        public HealthController(AppDbContext db)
        {
            _db = db;
        }

        [HttpGet]
        public async Task<IActionResult> GetHealth()
        {
            var userCount = await _db.Users.CountAsync();

            return Ok(new
            {
                status = "ok",
                users = userCount
            });
        }
    }
}
