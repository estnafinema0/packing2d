using Microsoft.AspNetCore.Mvc;
using Packing2D.Contracts;

namespace Packing2D.Server.Controllers
{
    /// <summary>
    /// Выполняет эпохи островной модели генетического алгоритма. Сервис не
    /// хранит состояния: популяция острова приходит в запросе и возвращается
    /// в ответе, поэтому любую эпоху можно повторить на другом сервисе.
    /// </summary>
    [ApiController]
    [Route("api/[controller]")]
    public class EpochsController : ControllerBase
    {
        /// <summary>Верхняя граница длины эпохи, чтобы один запрос не занимал сервис надолго</summary>
        public const int MaxGenerations = 10000;

        [HttpPost]
        public ActionResult<EpochResponse> RunEpoch(EpochRequest request, CancellationToken token)
        {
            if (request.Figures.Length == 0)
                return StatusCode(400, "At least one figure is required");
            if (request.Generations < 1 || request.Generations > MaxGenerations)
                return StatusCode(400, $"Generations must be between 1 and {MaxGenerations}");

            try
            {
                return EpochCalculation.Run(request, Environment.ProcessorCount, token);
            }
            catch (ArgumentException error)
            {
                return StatusCode(400, error.Message);
            }
        }
    }
}
