using FakeHTTPServer.DataAccess;
using FakeHTTPServer.Dto;
using FakeHTTPServer.Entities;
using FakeHTTPServer.Repository;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

var listener = new TcpListener(IPAddress.Parse("192.168.0.187"), 27001);
listener.Start();

Console.WriteLine("Fake TCP Resr API Server started");
Console.WriteLine("192.168.0.187:27001/products");
Console.WriteLine("192.168.0.187:27001/products/1");

while (true)
{
    var client = await listener.AcceptTcpClientAsync();

    _ = Task.Run(async () =>
    {
        await HandleClientAsync(client);
    });
}

static async Task HandleClientAsync(TcpClient client)
{
    using (client)
    {
        await using (var stream = client.GetStream())
        {
            var buffer = new byte[8192];
            var count = await stream.ReadAsync(buffer);
            var rawRequest = Encoding.UTF8.GetString(buffer, 0, count);
            Console.WriteLine("------------REQUEST------------");
            Console.WriteLine(rawRequest);

            var request = HttpRequest.Parse(rawRequest);
            var response = await Router.HandleAsync(request);

            var bytes = Encoding.UTF8.GetBytes(response);
            await stream.WriteAsync(bytes);
        }
    }
}

public static class Router
{
    public static async Task<string> HandleAsync(HttpRequest request)
    {
        StepDBContext context = new StepDBContext();
        ProductRepository repo = new ProductRepository(context);

        if (request.Method == "GET" && request.Path == "/products")
        {
            var products = await repo.GetAllAsync();
            return HttpResponse.Parse(products);
        }

        if (request.Method == "GET" && request.Path.StartsWith("/products/"))
        {
            var idText = request.Path.Replace("/products/", "");

            if (!int.TryParse(idText, out var id))
            {
                return HttpResponse.Parse(new { message = "Invalid product id" });
            }

            var product = await repo.GetAsync(id);
            if (product is null)
            {
                return HttpResponse.Parse(new { message = "Product not found" });
            }

            return HttpResponse.Parse(product);
        }

        if (request.Method == "POST" && request.Path == "/products" && request.Body != "")
        {
            var dto = JsonSerializer.Deserialize<ProductCreateDto>(request.Body, new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true
            });

            if (dto is null || string.IsNullOrEmpty(dto.Name))
            {
                return HttpResponse.Parse(new { message = "Invalid product data" });
            }

            var product = new Product
            {
                Name = dto.Name,
                Price = dto.Price
            };

            await repo.AddAsync(product);

            return HttpResponse.Parse(product);
        }

        if (request.Method == "PUT" && request.Path.StartsWith("/products/") && request.Body != "")
        {
            var idText = request.Path.Replace("/products/", "");

            if (!int.TryParse(idText, out var id))
            {
                return HttpResponse.Parse(new { message = "Invalid product id" });
            }

            var dto = JsonSerializer.Deserialize<ProductCreateDto>(request.Body, new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true
            });

            var product = await repo.GetAsync(id);

            if (product is null)
            {
                return HttpResponse.Parse(new { message = "Product not found" });
            }

            product.Name = dto.Name;
            product.Price = dto.Price;

            await repo.UpdateAsync(product);

            return HttpResponse.Parse(product);
        }

        if (request.Method == "DELETE" && request.Path.StartsWith("/products/"))
        {
            var idText = request.Path.Replace("/products/", "");

            if (!int.TryParse(idText, out var id))
            {
                return HttpResponse.Parse(new { message = "Invalid product id" });
            }

            var product = await repo.GetAsync(id);

            if (product is null)
            {
                return HttpResponse.Parse(new { message = "Product not found" });
            }

            await repo.DeleteAsync(id);

            return HttpResponse.Parse(new { message = "Product deleted" });
        }

        if (request.Method == "PATCH" && request.Path.StartsWith("/products/") && request.Body != "")
        {
            var idText = request.Path.Replace("/products/", "");

            if (!int.TryParse(idText, out var id))
            {
                return HttpResponse.Parse(new { message = "Invalid product id" });
            }

            var product = await repo.GetAsync(id);

            if (product is null)
            {
                return HttpResponse.Parse(new { message = "Product not found" });
            }

            var json = JsonNode.Parse(request.Body);

            if (json["name"] != null)
                product.Name = json["name"].ToString();

            if (json["price"] != null)
                product.Price = json["price"].GetValue<decimal>();

            await repo.UpdateAsync(product);

            return HttpResponse.Parse(product);
        }

        return HttpResponse.Parse(null);
    }
}

public class HttpRequest
{
    public string Method { get; set; }
    public string Path { get; set; }
    public string Body { get; set; }

    public static HttpRequest Parse(string raw)
    {
        var lines = raw.Split("\n", StringSplitOptions.RemoveEmptyEntries);

        var firstLine = lines[0].Trim();
        var parts = firstLine.Split(' ');

        var body = lines.Length > 1 ?
            string.Join("\n", lines.Skip(1))
            : "";

        return new HttpRequest
        {
            Method = parts[0].Trim().ToUpper(),
            Path = parts[1].Trim(),
            Body = body.Trim()
        };
    }
}

public static class HttpResponse
{
    public static string Parse(object? data)
    {
        return JsonSerializer.Serialize(data, new JsonSerializerOptions
        {
            WriteIndented = true
        });
    }
}
