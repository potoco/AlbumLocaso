using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace paraleeria.Pages
{
    public class GaleriaModel : PageModel
    {
        private static readonly string[] ExtensionesPermitidas = [".jpg", ".jpeg"];
        private readonly IWebHostEnvironment _environment;

        public GaleriaModel(IWebHostEnvironment environment)
        {
            _environment = environment;
        }

        public void OnGet()
        {
        }

        public async Task<JsonResult> OnGetAlbumAsync([FromServices] AlbumTV servicio, int proporcion, int ancho, int alto)
        {
            Response.Headers.CacheControl = "no-store";
            var album = await servicio.Preparar(proporcion, ancho, alto, HttpContext.RequestAborted);
            return new JsonResult(new
            {
                fotos = album.Hojas.Sum(h => h.Count),
                album.Omitidas,
                album.Ancho,
                album.Alto,
                hojas = album.Hojas.Select((grupo, i) => new
                {
                    panoramica = grupo[0].Ratio >= 1.55,
                    archivos = grupo.Select(f => f.Archivo.Name),
                    titulo = string.Join(", ", grupo.Select(f => f.Titulo)),
                    url = Url.Page("/Galeria", "Hoja", new { version = album.Version, numero = i + 1 })
                })
            });
        }

        public async Task<IActionResult> OnGetHojaAsync([FromServices] AlbumTV servicio, string? version, int numero)
        {
            if (version?.Length != 64) return NotFound();
            var jpeg = await servicio.ObtenerHoja(version, numero, HttpContext.RequestAborted);
            if (jpeg == null) return NotFound();
            Response.Headers.CacheControl = "private, max-age=86400, immutable";
            return File(jpeg, "image/jpeg");
        }

        public JsonResult OnGetFotos()
        {
            var fotos = _environment.WebRootFileProvider
                .GetDirectoryContents("fotos")
                .Where(archivo => !archivo.IsDirectory &&
                    ExtensionesPermitidas.Contains(Path.GetExtension(archivo.Name), StringComparer.OrdinalIgnoreCase))
                .OrderBy(archivo => archivo.Name, StringComparer.OrdinalIgnoreCase)
                .Select(archivo => new
                {
                    nombre = archivo.Name,
                    url = Url.Content($"~/fotos/{Uri.EscapeDataString(archivo.Name)}")
                });

            return new JsonResult(fotos);
        }
    }
}
