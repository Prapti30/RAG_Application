using System.Net.Http.Headers;
using System.Text.Json;
using Azure;
using Azure.Search.Documents;
using Azure.Search.Documents.Models;
using System.Diagnostics; // ✅ moved here
using Microsoft.Extensions.Configuration;
using System.Linq;

namespace AzureAIChatbot.Services
{
    public class AzureSearchService
    {
        private readonly string _endpoint;
        private readonly string _apiKey;
        private readonly string _imageIndex;
        private readonly string _vectorFieldName = "vector"; // Vector field in Azure Search
        private readonly HttpClient _httpClient;
        private readonly string _huggingFaceToken;

        public AzureSearchService(IConfiguration configuration)
        {
            _endpoint = configuration["AzureAI:SearchEndpoint"]!;
            _apiKey = configuration["AzureAI:SearchKey"]!;
            _imageIndex = configuration["AzureAI:ImageIndex"]!;
            _huggingFaceToken = configuration["HuggingFace:ApiKey"]!;

            _httpClient = new HttpClient();
            _httpClient.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        }

        // ✅ Call Python to generate embeddings
        public async Task<float[]> GetImageEmbeddingViaPython(string imagePath)
        {
            var psi = new ProcessStartInfo
            {
                FileName = "python",
                Arguments = $"generate_embedding.py \"{imagePath}\"",
                RedirectStandardOutput = true,
                RedirectStandardError = true, // ✅ Capture errors
                UseShellExecute = false,
                CreateNoWindow = true
            };

            using var process = Process.Start(psi);

            string output = await process.StandardOutput.ReadToEndAsync();
            string errorOutput = await process.StandardError.ReadToEndAsync();
            process.WaitForExit();

            if (!string.IsNullOrWhiteSpace(errorOutput))
            {
                Console.WriteLine("Python error: " + errorOutput);
            }

            if (string.IsNullOrWhiteSpace(output))
            {
                Console.WriteLine("Python script did not return output.");
                return Array.Empty<float>();
            }

            // Convert space-separated floats to array
            return output.Split(' ', StringSplitOptions.RemoveEmptyEntries)
                        .Select(s => float.Parse(s))
                        .ToArray();
        }

        // ✅ Search Azure Cognitive Search with vector embeddings
        public async Task<string?> SearchByImageVectorAsync(float[] imageEmbedding, int k)
        {
            var client = new SearchClient(new Uri(_endpoint), _imageIndex, new AzureKeyCredential(_apiKey));

            var vectorQuery = new VectorizedQuery(imageEmbedding)
            {
                KNearestNeighborsCount = k,
                Fields = { _vectorFieldName }
            };

            var options = new SearchOptions
            {
                Size = 1,
                Select = { "description" },
                VectorSearch = new VectorSearchOptions { Queries = { vectorQuery } }
            };

            var results = await client.SearchAsync<SearchDocument>("*", options);

            await foreach (var res in results.Value.GetResultsAsync())
            {
                if (res.Document.TryGetValue("description", out var desc))
                    return desc?.ToString();
            }

            return null;
        }
    }
}
