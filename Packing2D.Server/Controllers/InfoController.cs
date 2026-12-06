using Microsoft.AspNetCore.Mvc;
using Packing2D.Contracts;

namespace Packing2D.Server.Controllers
{
    /// <summary>Проверка доступности сервиса</summary>
    [ApiController]
    [Route("api/[controller]")]
    public class InfoController : ControllerBase
    {
        [HttpGet]
        public ServiceInfo GetInfo()
        {
            return new ServiceInfo
            {
                MachineName = Environment.MachineName,
                ProcessorCount = Environment.ProcessorCount
            };
        }
    }
}
