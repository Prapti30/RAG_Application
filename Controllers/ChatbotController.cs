using Microsoft.AspNetCore.Mvc;
using AzureAIChatbot.Services;
using System.IO;

public class ChatbotController : Controller
{
    private readonly IChatbotService _chatbotService;
    private readonly AzureSearchService _azureSearchService;
    private readonly IConfiguration _config;

    public ChatbotController(
        IChatbotService chatbotService,
        AzureSearchService azureSearchService,
        IConfiguration config)
    {
        _chatbotService = chatbotService;
        _azureSearchService = azureSearchService;
        _config = config;
    }

    [HttpPost]
    [Route("api/chatbot/ask")]
    public async Task<IActionResult> Ask(IFormFile image, string question)
    {
        string resultMessage;
        string base64Image = null; // ✅ Store uploaded image as Base64 string

        try
        {
            if (image != null && image.Length > 0)
            {
                // ✅ Save uploaded image temporarily
                var tempPath = Path.Combine(Path.GetTempPath(), image.FileName);
                using (var stream = new FileStream(tempPath, FileMode.Create))
                {
                    await image.CopyToAsync(stream);
                }

                // ✅ Convert to Base64 for displaying in view
                using (var ms = new MemoryStream())
                {
                    await image.CopyToAsync(ms);
                    base64Image = Convert.ToBase64String(ms.ToArray());
                }

                // ✅ Get embedding from Python script
                var embedding = await _azureSearchService.GetImageEmbeddingViaPython(tempPath);

                if (embedding == null || embedding.Length == 0)
                    return BadRequest("Failed to generate image embedding.");

                // ✅ Search Azure Cognitive Search
                var description = await _azureSearchService.SearchByImageVectorAsync(embedding, 3);

                resultMessage = description != null
                    ? $"🖼️ Top Image Match: {description}"
                    : "❌ No match found for the uploaded image.";
            }
            else if (!string.IsNullOrWhiteSpace(question))
            {
                // Text search via OpenAI
                resultMessage = await _chatbotService.GetChatCompletionAsync(question);
            }
            else
            {
                resultMessage = " Please provide a question or upload an image.";
            }

            // ✅ Return JSON with both answer and image
            return Json(new
            {
                answer = resultMessage,
                image = base64Image != null ? $"data:image/jpeg;base64,{base64Image}" : null
            });
        }
        catch (Exception ex)
        {
            return StatusCode(500, $"❌ Error: {ex.Message}\n{ex.StackTrace}");
        }
    }
}
