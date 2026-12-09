using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using RestauranteApi.Data;
using RestauranteApi.Hubs;
using RestauranteApi.Models;

var builder = WebApplication.CreateBuilder(args);

// 1. Controladores (con enums legibles como texto en JSON/Swagger)
builder.Services.AddControllers()
    .AddJsonOptions(options =>
    {
        options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter());
    });

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

// 2. Conexión a PostgreSQL con soporte para ENUMs y JSONB
var connectionString = builder.Configuration.GetConnectionString("DefaultConnection");
var dataSourceBuilder = new NpgsqlDataSourceBuilder(connectionString);
dataSourceBuilder.EnableDynamicJson();
dataSourceBuilder.MapEnum<RolUsuario>("rol_usuario");
dataSourceBuilder.MapEnum<EstadoMesa>("estado_mesa");
dataSourceBuilder.MapEnum<EstadoTurno>("estado_turno");
dataSourceBuilder.MapEnum<CategoriaPlato>("categoria_plato");
dataSourceBuilder.MapEnum<EstadoPedido>("estado_pedido");
dataSourceBuilder.MapEnum<MetodoPago>("metodo_pago");
var dataSource = dataSourceBuilder.Build();

builder.Services.AddDbContext<RestauranteDbContext>(options =>
    options.UseNpgsql(dataSource));

// 3. SignalR y CORS
builder.Services.AddSignalR();
builder.Services.AddCors(options =>
{
    options.AddPolicy("PermitirFrontend", policy =>
    {
        policy.WithOrigins("http://localhost:5173", "http://localhost:3000")
              .AllowAnyHeader()
              .AllowAnyMethod()
              .AllowCredentials();
    });
});

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseCors("PermitirFrontend");
app.UseAuthorization();
app.MapControllers();
app.MapHub<PedidosHub>("/hubs/pedidos");

app.Run();