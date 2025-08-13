// Required namespaces for Azure OpenAI, Cognitive Search, SQL, and general .NET functionalities
using Azure;
using Azure.AI.OpenAI;
using Azure.AI.OpenAI.Chat;
using AzureAIChatbot.Services;
using Microsoft.Extensions.Configuration;
using OpenAI.Chat;
using System;
using System.Collections.Generic;
using System.Data.SqlClient;
using System.Threading.Tasks;

// ChatbotService class implements the IChatbotService interface
public class ChatbotService : IChatbotService
{
    // Fields to store configuration and dependencies
    private readonly IConfiguration _configuration;
    private readonly ChatClient _chatClient;
    private readonly string _searchEndpoint;
    private readonly string _searchIndex;
    private readonly string _searchKey;
    private readonly string _connectionString;

    // Constructor to initialize chatbot service with configuration settings
    public ChatbotService(IConfiguration configuration)
    {
        _configuration = configuration;

        // Read Azure OpenAI configuration (Endpoint, Deployment Name, API Key)
        var endpoint = _configuration["AzureOpenAI:Endpoint"]!;
        var deployment = _configuration["AzureOpenAI:DeploymentName"]!;
        var key = _configuration["AzureOpenAI:Key"]!;

        // Read Azure Cognitive Search configuration (Endpoint, Index, API Key)
        _searchEndpoint = _configuration["AzureAI:SearchEndpoint"]!;
        _searchIndex = _configuration["AzureAI:TextIndex"]!;
        _searchKey = _configuration["AzureAI:SearchKey"]!;

        // Get SQL Server connection string from config
        _connectionString = _configuration.GetConnectionString("SqlServer")!;

        // Create Azure OpenAI client and chat client instance
        var credential = new AzureKeyCredential(key);
        var azureClient = new AzureOpenAIClient(new Uri(endpoint), credential);
        _chatClient = azureClient.GetChatClient(deployment);
    }

    // Main method that handles user queries and returns chatbot responses
    public async Task<string> GetChatCompletionAsync(string userQuery)
    {
        // Step 1: Try extracting a cryptocurrency name from the user query
        string? coinName = await ExtractCoinNameAsync(userQuery);
        if (!string.IsNullOrEmpty(coinName))
        {
            // If a coin is found, check SQL database for matching record
            string? responseFromDb = QuerySqlForCoin(coinName);
            if (!string.IsNullOrEmpty(responseFromDb))
                return responseFromDb;
        }

        // Step 2: Detect the user's intent (e.g., asking about crypto, FAQs, or general question)
        string intent = await DetectIntentAsync(userQuery);

        // Step 3: Choose an appropriate system prompt based on detected intent
        string systemPrompt = intent switch
        {
            "crypto" => "You are an expert in cryptocurrency. Provide accurate and clear information about cryptocurrencies using Azure Cognitive Search.Also you can understand user question even if there are spelling mistakes.",
            "faq" => "You are a helpful assistant that answers frequently asked user questions using Azure Search.Also you can understand user question even if there are spelling mistakes.",
           // _ => "You are a knowledgeable assistant that answers questions using Azure Cognitive Search content."
        };

        // Set chat completion options like temperature (controls randomness)
        var options = new ChatCompletionOptions
        {
            Temperature = 0.7f,
        };

        // Add Azure Cognitive Search as a data source for answering queries
#pragma warning disable AOAI001
        options.AddDataSource(new AzureSearchChatDataSource
        {
            Endpoint = new Uri(_searchEndpoint),
            IndexName = _searchIndex,
            Authentication = DataSourceAuthentication.FromApiKey(_searchKey),
        });
#pragma warning restore AOAI001

        // Create messages: system message with role + user query
        var messages = new List<ChatMessage>
        {
            new SystemChatMessage(systemPrompt),
            new UserChatMessage(userQuery)
        };

        // Get response from Azure OpenAI
        ChatCompletion completion = await _chatClient.CompleteChatAsync(messages, options);

        // Return the text from the chatbot's response
        return completion.Content[0].Text;
    }

    // Step 4: Extract coin name from the user's query using OpenAI model
    public async Task<string?> ExtractCoinNameAsync(string userQuery)
    {
        var messages = new List<ChatMessage>
        {
            // System prompt instructs AI to extract only the coin name
            new SystemChatMessage("You are an assistant that extracts the cryptocurrency name mentioned in the query. Respond with only the coin name and nothing else. If no coin is found, return an empty response."),
            new UserChatMessage(userQuery)
        };

        var options = new ChatCompletionOptions
        {
            Temperature = 0.0f, // No randomness
            MaxTokens = 20      // Limit response size
        };

        // Get response from OpenAI
        ChatCompletion completion = await _chatClient.CompleteChatAsync(messages, options);
        string result = completion.Content[0].Text.Trim();

        // Return the coin name if found, otherwise null
        return string.IsNullOrWhiteSpace(result) ? null : result;
    }

    // Step 5: Determine the intent behind the user's query
    private async Task<string> DetectIntentAsync(string userQuery)
    {
        var messages = new List<ChatMessage>
        {
            // System prompt tells AI to classify query as 'crypto', 'faq', or 'general'
            new SystemChatMessage("You are an intent classifier. Classify the following query into one of these intents: 'crypto', 'faq', or 'general'. Respond with only one word."),
            new UserChatMessage(userQuery)
        };

        var options = new ChatCompletionOptions
        {
            Temperature = 0.0f,
            MaxTokens = 10
        };

        // Get intent from OpenAI response
        ChatCompletion completion = await _chatClient.CompleteChatAsync(messages, options);
        string result = completion.Content[0].Text.Trim().ToLower();

        // Ensure result is one of the expected values; fallback to "general"
        return result switch
        {
            "crypto" or "faq" => result,
            _ => "faq" // or "crypto" if you prefer a different fallback
        };

    }

    // Step 6: Query the SQL database to find information about a specific coin
    private string? QuerySqlForCoin(string coinName)
    {
        try
        {
            // Open SQL connection
            using SqlConnection connection = new SqlConnection(_connectionString);
            connection.Open();

            // Query to find the coin by name
            string sql = "SELECT * FROM Bitcoin WHERE Name = @name";
            using SqlCommand command = new SqlCommand(sql, connection);
            command.Parameters.AddWithValue("@name", coinName);

            // Execute the query and read results
            using SqlDataReader reader = command.ExecuteReader();
            if (!reader.HasRows)
                return $"❌ No record found for coin '{coinName}'.";

            string result = "";
            while (reader.Read())
            {
                // Loop through all columns and build the result string
                for (int i = 0; i < reader.FieldCount; i++)
                {
                    string columnName = reader.GetName(i);

                    // Skip internal ID column
                     if (columnName.Equals("BitcoinId", StringComparison.OrdinalIgnoreCase) ||
                    columnName.Equals("DateCreated", StringComparison.OrdinalIgnoreCase) ||
                    columnName.Equals("LastUpdated", StringComparison.OrdinalIgnoreCase))
                    continue;

                    result += $"{columnName}: {reader[columnName]}\n";
                }
                result += "\n"; // Add spacing between records
            }

            return result;
        }
        catch (Exception ex)
        {
            // Return error message in case of failure
            return $"❌ SQL ERROR: {ex.Message}";
        }
    }
}
