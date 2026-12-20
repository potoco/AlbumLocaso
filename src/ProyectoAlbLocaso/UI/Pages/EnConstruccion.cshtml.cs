using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace FrontUI.Pages;

public class EnConstruccionModel : PageModel
{
    public string Proveedor { get; private set; } = string.Empty;

    public IActionResult OnGet(string proveedor)
    {
        if (proveedor is not ("Microsoft" or "Apple"))
            return NotFound();

        Proveedor = proveedor;
        return Page();
    }
}
