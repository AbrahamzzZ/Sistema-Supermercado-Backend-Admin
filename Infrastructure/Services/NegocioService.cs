using Domain.Model;
using Domain.Model.Dto.Negocio;
using FluentValidation;
using Infrastructure.Repository;
using Infrastructure.Repository.InterfacesRepository;
using Infrastructure.Repository.InterfacesServices;
using Microsoft.Extensions.Logging;
using Utilities.IA;
using Utilities.Shared;

namespace Infrastructure.Services
{
    public class NegocioService : INegocioService
    {
        private readonly INegocioRepository _negocioRepository;
        private readonly IValidator<Negocio> _validator;
        private readonly IAssistantClient _assistant;
        private readonly IMicroserviciosApiClient _microservicios;
        private readonly ILogger<NegocioService> _logger;

        public NegocioService(INegocioRepository negocioRepository, IValidator<Negocio> validator, IAssistantClient assistant,
            IMicroserviciosApiClient microservicios, ILogger<NegocioService> logger)
        {
            _logger = logger;
            _negocioRepository = negocioRepository;
            _validator = validator;
            _assistant = assistant;
            _microservicios = microservicios;
        }

        public async Task<ApiResponse<Negocio>> ObtenerNegocioAsync(int idNegocio)
        {
            var negocio = await _negocioRepository.ObtenerNegocioAsync(idNegocio);
            if (negocio == null)
                return new ApiResponse<Negocio> { IsSuccess = false, Message = Mensajes.MESSAGE_QUERY_NOT_FOUND };

            return new ApiResponse<Negocio> { IsSuccess = true, Message = Mensajes.MESSAGE_QUERY, Data = negocio };
        }

        public async Task<ApiResponse<object>> EditarNegocioAsync(Negocio negocio)
        {
            if (negocio == null)
                return ReglaIncumplida<object>(Mensajes.MESSAGE_NULL, "EditarNegocioAsync", negocio?.Id_Negocio);

            var validationResult = await _validator.ValidateAsync(negocio);
            if (!validationResult.IsValid)
                return ReglaIncumplida<object>(string.Join(" | ", validationResult.Errors.Select(e => e.ErrorMessage)), "EditarNegocioAsync", negocio?.Id_Negocio);

            var negocioExistente = await _negocioRepository.ObtenerNegocioAsync(negocio.Id_Negocio);
            if (negocioExistente == null)
                return ReglaIncumplida<object>(Mensajes.MESSAGE_QUERY_NOT_FOUND, "EditarNegocioAsync", negocio?.Id_Negocio);

            var result = await _negocioRepository.EditarNegocioAsync(negocio);
            if (result > 0)
                return new ApiResponse<object> { IsSuccess = true, Message = Mensajes.MESSAGE_UPDATE };

            return ReglaIncumplida<object>(Mensajes.MESSAGE_UPDATE_FAILLED, "EditarNegocioAsync", negocio?.Id_Negocio);
        }

        public Task<ApiResponse<List<ProductoMasComprado>>> ObtenerProductoMasComprado()
            => ReporteAsync("productos-comprados", _negocioRepository.ObtenerNombresProductosAsync, "Producto", (nombre, total) => new ProductoMasComprado { Nombre_Producto = nombre, Cantidad_Comprada = total });

        public Task<ApiResponse<List<ProductoMasVendido>>> ObtenerProductoMasVendido()
            => ReporteAsync("productos-vendidos", _negocioRepository.ObtenerNombresProductosAsync, "Producto", (nombre, total) => new ProductoMasVendido { Nombre_Producto = nombre, Cantidad_Vendida = total });

        public Task<ApiResponse<List<TopCliente>>> ObtenerTopClientes()
            => ReporteAsync("top-clientes", _negocioRepository.ObtenerNombresClientesAsync, "Cliente", (nombre, total) => new TopCliente { Nombre_Completo = nombre, Compras_Totales = total });

        public Task<ApiResponse<List<TopProveedor>>> ObtenerTopProveedores()
            => ReporteAsync("top-proveedores", _negocioRepository.ObtenerNombresProveedoresAsync, "Proveedor", (nombre, total) => new TopProveedor { Nombre_Completo = nombre, Compras_Totales = total });

        public Task<ApiResponse<List<ViajesTransportista>>> ObtenerViajesTransportista()
            => ReporteAsync("viajes-transportista", _negocioRepository.ObtenerNombresTransportistasAsync, "Transportista", (nombre, total) => new ViajesTransportista { Nombre_Completo = nombre, Viajes_Realizados = total });

        public Task<ApiResponse<List<EmpleadoProductivo>>> ObtenerEmpleadosProductivos()
            => ReporteAsync("ventas-empleado", NombresEmpleadosAsync, "Empleado", (nombre, total) => new EmpleadoProductivo { Nombre_Completo = nombre, Ventas_Empleado = total });

        private async Task<ApiResponse<List<T>>> ReporteAsync<T>(
            string reporte,
            Func<IEnumerable<int>, Task<Dictionary<int, string>>> obtenerNombres,
            string etiqueta,
            Func<string, int, T> crear)
        {
            var totales = await _microservicios.ObtenerEstadisticaAsync(reporte);
            if (totales == null)
                return new ApiResponse<List<T>> { IsSuccess = false, Message = Mensajes.MESSAGE_SERVICIO_NO_DISPONIBLE };

            if (totales.Count == 0)
                return new ApiResponse<List<T>> { IsSuccess = false, Message = Mensajes.MESSAGE_QUERY_EMPTY };

            var nombres = await obtenerNombres(totales.Select(t => t.Id));
            var lista = totales
                .Select(t => crear(nombres.GetValueOrDefault(t.Id) ?? $"{etiqueta} #{t.Id}", t.Total))
                .ToList();

            _logger.LogInformation("Reporte {Reporte} generado con {Cantidad} registros", reporte, lista.Count);
            return new ApiResponse<List<T>> { IsSuccess = true, Message = Mensajes.MESSAGE_QUERY, Data = lista };
        }

        private async Task<Dictionary<int, string>> NombresEmpleadosAsync(IEnumerable<int> ids)
        {
            var nombres = new Dictionary<int, string>();
            foreach (var id in ids.Distinct())
            {
                var nombre = await _microservicios.ObtenerNombreUsuarioAsync(id);
                if (!string.IsNullOrWhiteSpace(nombre))
                    nombres[id] = nombre;
            }
            return nombres;
        }

        public async Task<ApiResponse<string>> AnalisisIA(string? prompt, CancellationToken cancellationToken = default)
        {
            var tipo = Reglas.DetectarTipoAnalisis(prompt);
            if (tipo == TipoAnalisis.Invalido)
                return ReglaIncumplida<string>(Mensajes.MESSAGE_IA_FAILLED, "AnalisisIA");

            var datos = await ObtenerDatosAnalisisAsync(tipo);
            if (datos == null)
                return new ApiResponse<string> { IsSuccess = false, Message = Mensajes.MESSAGE_SERVICIO_NO_DISPONIBLE };

            if (string.IsNullOrWhiteSpace(datos))
                return ReglaIncumplida<string>(Mensajes.MESSAGE_IA_SIN_DATOS, "AnalisisIA");

            var promptFinal = $"Datos del negocio:\n{datos}\n\nPregunta del usuario:\n{prompt}";

            return await GenerarRespuestaIAAsync(promptFinal, tipo.ToString(), cancellationToken);
        }

        public async Task<ApiResponse<string>> ResumirGraficoIA(
            string? claveEstadistica,
            CancellationToken cancellationToken = default)
        {
            var clave = claveEstadistica?.Trim().ToLowerInvariant();
            string titulo;
            string datos;

            switch (clave)
            {
                case "comprados":
                {
                    var reporte = await ObtenerProductoMasComprado();
                    if (!reporte.IsSuccess) return FalloReporteIA(reporte.Message);
                    titulo = "Productos más comprados";
                    datos = string.Join("\n", (reporte.Data ?? []).Select(x => $"{x.Nombre_Producto}: {x.Cantidad_Comprada} unidades compradas"));
                    break;
                }
                case "vendidos":
                {
                    var reporte = await ObtenerProductoMasVendido();
                    if (!reporte.IsSuccess) return FalloReporteIA(reporte.Message);
                    titulo = "Productos más vendidos";
                    datos = string.Join("\n", (reporte.Data ?? []).Select(x => $"{x.Nombre_Producto}: {x.Cantidad_Vendida} unidades vendidas"));
                    break;
                }
                case "clientes":
                {
                    var reporte = await ObtenerTopClientes();
                    if (!reporte.IsSuccess) return FalloReporteIA(reporte.Message);
                    titulo = "Clientes frecuentes";
                    datos = string.Join("\n", (reporte.Data ?? []).Select(x => $"{x.Nombre_Completo}: {x.Compras_Totales} compras"));
                    break;
                }
                case "proveedores":
                {
                    var reporte = await ObtenerTopProveedores();
                    if (!reporte.IsSuccess) return FalloReporteIA(reporte.Message);
                    titulo = "Proveedores preferidos";
                    datos = string.Join("\n", (reporte.Data ?? []).Select(x => $"{x.Nombre_Completo}: {x.Compras_Totales} compras"));
                    break;
                }
                case "empleados":
                {
                    var reporte = await ObtenerEmpleadosProductivos();
                    if (!reporte.IsSuccess) return FalloReporteIA(reporte.Message);
                    titulo = "Empleados más productivos";
                    datos = string.Join("\n", (reporte.Data ?? []).Select(x => $"{x.Nombre_Completo}: {x.Ventas_Empleado} ventas"));
                    break;
                }
                case "transportistas":
                {
                    var reporte = await ObtenerViajesTransportista();
                    if (!reporte.IsSuccess) return FalloReporteIA(reporte.Message);
                    titulo = "Viajes de transportistas";
                    datos = string.Join("\n", (reporte.Data ?? []).Select(x => $"{x.Nombre_Completo}: {x.Viajes_Realizados} viajes"));
                    break;
                }
                default:
                    return ReglaIncumplida<string>(Mensajes.MESSAGE_IA_FAILLED, "ResumirGraficoIA");
            }

            if (string.IsNullOrWhiteSpace(datos))
                return ReglaIncumplida<string>(Mensajes.MESSAGE_IA_SIN_DATOS, "ResumirGraficoIA");

            var promptFinal =
                $"Resume el reporte \"{titulo}\" usando exclusivamente estos datos:\n{datos}\n\n" +
                "Son totales agregados; no se proporcionan transacciones individuales ni un período de tiempo. " +
                "Describe lo que muestran los datos, pero no infieras tendencias temporales, causas ni comportamientos habituales.";

            return await GenerarRespuestaIAAsync(promptFinal, $"grafico-{clave}", cancellationToken);
        }

        private async Task<ApiResponse<string>> GenerarRespuestaIAAsync(
            string prompt,
            string tipoAnalisis,
            CancellationToken cancellationToken)
        {
            string respuesta;
            try
            {
                respuesta = await _assistant.GenerateAsync(prompt, cancellationToken);
            }
            catch (OperationCanceledException ex) when (!cancellationToken.IsCancellationRequested)
            {
                _logger.LogError(ex, "Tiempo de espera agotado al generar el análisis con IA de tipo {TipoAnalisis}", tipoAnalisis);
                return new ApiResponse<string> { IsSuccess = false, Message = Mensajes.MESSAGE_IA_NO_DISPONIBLE };
            }
            catch (Exception ex) when (ex is HttpRequestException or System.Text.Json.JsonException or InvalidOperationException)
            {
                _logger.LogError(ex, "Error al generar el análisis con IA de tipo {TipoAnalisis}", tipoAnalisis);
                return new ApiResponse<string> { IsSuccess = false, Message = Mensajes.MESSAGE_IA_NO_DISPONIBLE };
            }

            _logger.LogInformation("Análisis con IA de tipo {TipoAnalisis} generado", tipoAnalisis);
            return new ApiResponse<string> { IsSuccess = true, Message = Mensajes.MESSAGE_IA, Data = respuesta };
        }

        private static ApiResponse<string> FalloReporteIA(string? mensaje)
        {
            var mensajeIa = mensaje == Mensajes.MESSAGE_SERVICIO_NO_DISPONIBLE
                ? Mensajes.MESSAGE_SERVICIO_NO_DISPONIBLE
                : Mensajes.MESSAGE_IA_SIN_DATOS;
            return new ApiResponse<string> { IsSuccess = false, Message = mensajeIa };
        }

        private async Task<string?> ObtenerDatosAnalisisAsync(TipoAnalisis tipo)
        {
            switch (tipo)
            {
                case TipoAnalisis.Producto:
                {
                    var productos = await _negocioRepository.ObtenerProductosActivosAsync();
                    var stocks = await _microservicios.ObtenerStocksAsync();
                    if (stocks == null) return null;

                    var stockPorProducto = stocks.ToDictionary(s => s.Id_Producto, s => s.Stock);
                    return string.Join("\n", productos.Select(p => $"{p.Value}: {stockPorProducto.GetValueOrDefault(p.Key)} unidades en stock"));
                }

                case TipoAnalisis.Categoria:
                    return string.Join("\n", await _negocioRepository.ObtenerNombresCategoriasAsync());

                case TipoAnalisis.Cliente:
                    return await TextoReporteAsync(ObtenerTopClientes(), x => $"{x.Nombre_Completo}: {x.Compras_Totales} compras");

                case TipoAnalisis.Proveedor:
                    return await TextoReporteAsync(ObtenerTopProveedores(), x => $"{x.Nombre_Completo}: {x.Compras_Totales} compras");

                case TipoAnalisis.Comprado:
                    return await TextoTendenciaAsync("tendencia-comprados", "unidades compradas");

                case TipoAnalisis.Vendido:
                    return await TextoTendenciaAsync("tendencia-vendidos", "unidades vendidas");

                default:
                    return "";
            }
        }

        private static async Task<string?> TextoReporteAsync<T>(Task<ApiResponse<List<T>>> reporte, Func<T, string> formato)
        {
            var respuesta = await reporte;
            if (respuesta.Message == Mensajes.MESSAGE_SERVICIO_NO_DISPONIBLE) return null;
            return string.Join("\n", (respuesta.Data ?? []).Select(formato));
        }

        private async Task<string?> TextoTendenciaAsync(string reporte, string unidad)
        {
            var tendencia = await _microservicios.ObtenerTendenciaAsync(reporte);
            if (tendencia == null) return null;

            var nombres = await _negocioRepository.ObtenerNombresProductosAsync(tendencia.Select(t => t.IdProducto));
            return string.Join("\n", tendencia.Select(t =>
                $"{nombres.GetValueOrDefault(t.IdProducto) ?? $"Producto #{t.IdProducto}"} ({t.Fecha:dd/MM/yyyy}): {t.Cantidad} {unidad}"));
        }

        private ApiResponse<T> ReglaIncumplida<T>(string? mensaje, string operacion, object? id = null)
        {
            _logger.LogWarning("Regla de negocio incumplida en {Operacion} (Id: {Id}): {Mensaje}", operacion, id, mensaje);
            return new ApiResponse<T> { IsSuccess = false, Message = mensaje };
        }
    }
}
