using System.Threading.Tasks;

namespace AzureAIChatbot.Services
{
    public interface IChatbotService
    {
        Task<string> GetChatCompletionAsync(string userQuery);
    }
}
