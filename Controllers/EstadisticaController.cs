using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Threading.Tasks;
using FerreteriaValdivia.Data;
using FerreteriaValdivia.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MySqlConnector;

namespace FerreteriaValdivia.Controllers
{
    public class EstadisticaController : Controller
    {
        private readonly AplicationDbContext _context;

        public EstadisticaController(AplicationDbContext context)
        {
            _context = context;
        }

        [HttpGet]
        public async Task<IActionResult> Index(
            int? kPoisson = null,
            int? kMinPoisson = null,
            double? valorYSuperior = null,
            double? valorYInferior = null,
            decimal? umbralMontoC = null)
        {
            var vm = await ConstruirViewModelAsync(
                kPoisson ?? 4,
                kMinPoisson ?? 6,
                valorYSuperior ?? 5200,
                valorYInferior ?? 3500,
                umbralMontoC ?? 250m);

            return View(vm);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Index(EstadisticaViewModel entrada)
        {
            var vm = await ConstruirViewModelAsync(
                entrada.KPoisson >= 0 ? entrada.KPoisson : 4,
                entrada.KMinPoisson >= 0 ? entrada.KMinPoisson : 6,
                entrada.ValorYSuperior,
                entrada.ValorYInferior,
                entrada.UmbralMontoC > 0 ? entrada.UmbralMontoC : 250m);

            return View(vm);
        }

        private async Task<EstadisticaViewModel> ConstruirViewModelAsync(
            int kPoisson,
            int kMinPoisson,
            double valorYSuperior,
            double valorYInferior,
            decimal umbralMontoC)
        {
            kPoisson = Math.Clamp(kPoisson, 0, 50);
            kMinPoisson = Math.Clamp(kMinPoisson, 0, 50);

            var vm = new EstadisticaViewModel
            {
                KPoisson = kPoisson,
                KMinPoisson = kMinPoisson,
                ValorYSuperior = valorYSuperior,
                ValorYInferior = valorYInferior,
                UmbralMontoC = umbralMontoC
            };

            var connString = _context.Database.GetConnectionString();
            if (string.IsNullOrWhiteSpace(connString))
                return vm;

            var montosReales = new List<decimal>();
            var recaudacionesDiarias = new List<double>();
            var ventasPorHora = new List<int>();

            using var conn = new MySqlConnection(connString);
            await conn.OpenAsync();

            // 1. sp_FrecuenciaCategorias
            int acumuladoFi = 0;
            using (var cmd = new MySqlCommand("sp_FrecuenciaCategorias", conn) { CommandType = CommandType.StoredProcedure })
            using (var reader = await cmd.ExecuteReaderAsync())
            {
                while (await reader.ReadAsync())
                {
                    int fi = reader["fi"] != DBNull.Value ? Convert.ToInt32(reader["fi"]) : 0;
                    acumuladoFi += fi;
                    vm.FrecuenciasCategoria.Add(new FrecuenciaCategoriaFila
                    {
                        Categoria = reader["Categoria"]?.ToString() ?? "Sin categoría",
                        Fi = fi,
                        FiAcumulada = acumuladoFi,
                        Hi = reader["hi"] != DBNull.Value ? Convert.ToDecimal(reader["hi"]) : 0m,
                        Porcentaje = reader["Porcentaje"] != DBNull.Value ? Convert.ToDecimal(reader["Porcentaje"]) : 0m
                    });
                }
            }

            // 2. sp_Est_FrecuenciaPagos
            using (var cmd = new MySqlCommand("sp_Est_FrecuenciaPagos", conn) { CommandType = CommandType.StoredProcedure })
            using (var reader = await cmd.ExecuteReaderAsync())
            {
                while (await reader.ReadAsync())
                {
                    vm.FrecuenciasPago.Add(new FrecuenciaPagoFila
                    {
                        MetodoPago = reader["MetodoPago"]?.ToString() ?? "Sin especificar",
                        Fi = reader["fi"] != DBNull.Value ? Convert.ToInt32(reader["fi"]) : 0,
                        Hi = reader["hi"] != DBNull.Value ? Convert.ToDecimal(reader["hi"]) : 0m,
                        Porcentaje = reader["Porcentaje"] != DBNull.Value ? Convert.ToDecimal(reader["Porcentaje"]) : 0m,
                        TotalBs = reader["TotalBs"] != DBNull.Value ? Convert.ToDecimal(reader["TotalBs"]) : 0m,
                        PromedioBs = reader["PromedioBs"] != DBNull.Value ? Convert.ToDecimal(reader["PromedioBs"]) : 0m
                    });
                }
            }

            // 3. sp_EstadisticaMontosVenta
            using (var cmd = new MySqlCommand("sp_EstadisticaMontosVenta", conn) { CommandType = CommandType.StoredProcedure })
            using (var reader = await cmd.ExecuteReaderAsync())
            {
                if (await reader.ReadAsync())
                {
                    vm.TotalDetalles = reader["TotalDetalles"] != DBNull.Value ? Convert.ToInt32(reader["TotalDetalles"]) : 0;
                    vm.RecaudacionTotal = reader["RecaudacionTotal"] != DBNull.Value ? Convert.ToDecimal(reader["RecaudacionTotal"]) : 0m;
                    vm.Media = reader["Media"] != DBNull.Value ? Convert.ToDecimal(reader["Media"]) : 0m;
                    vm.Minimo = reader["Minimo"] != DBNull.Value ? Convert.ToDecimal(reader["Minimo"]) : 0m;
                    vm.Maximo = reader["Maximo"] != DBNull.Value ? Convert.ToDecimal(reader["Maximo"]) : 0m;
                    vm.Rango = reader["Rango"] != DBNull.Value ? Convert.ToDecimal(reader["Rango"]) : 0m;
                    vm.VarianzaMuestral = reader["VarianzaMuestral"] != DBNull.Value ? Convert.ToDecimal(reader["VarianzaMuestral"]) : 0m;
                    vm.DesviacionEstandar = reader["DesviacionEstandar"] != DBNull.Value ? Convert.ToDecimal(reader["DesviacionEstandar"]) : 0m;
                    vm.CoeficienteVariacion = reader["CoeficienteVariacion"] != DBNull.Value ? Convert.ToDecimal(reader["CoeficienteVariacion"]) : 0m;
                }
            }

            // 4. sp_Est_RecaudacionDiaria
            using (var cmd = new MySqlCommand("sp_Est_RecaudacionDiaria", conn) { CommandType = CommandType.StoredProcedure })
            using (var reader = await cmd.ExecuteReaderAsync())
            {
                while (await reader.ReadAsync())
                {
                    if (reader["RecaudacionDia"] != DBNull.Value)
                        recaudacionesDiarias.Add(Convert.ToDouble(reader["RecaudacionDia"]));
                }
            }

            // 5. sp_Est_DemandaPorHora
            using (var cmd = new MySqlCommand("sp_Est_DemandaPorHora", conn) { CommandType = CommandType.StoredProcedure })
            using (var reader = await cmd.ExecuteReaderAsync())
            {
                while (await reader.ReadAsync())
                {
                    if (reader["TotalVentasHora"] != DBNull.Value)
                        ventasPorHora.Add(Convert.ToInt32(reader["TotalVentasHora"]));
                }
            }

            // Detalle real para mediana, cuartiles, unidades y probabilidades
            var cantidadesUnidades = new List<int>();
            var detalleProb = new List<(int idVenta, string categoria, string metodoPago, decimal monto)>();

            const string sqlDetalle = @"
                SELECT
                    dv.id_Venta,
                    COALESCE(c.Nombre_categoria, 'Sin categoría') AS Categoria,
                    COALESCE(p_pago.MetodoPago, 'Sin pago') AS MetodoPago,
                    dv.Cantidad,
                    (dv.Cantidad * dv.Precio_Unitario) AS Monto
                FROM DetalleVenta dv
                INNER JOIN Productos pr ON dv.id_Producto = pr.CodigoProducto
                LEFT JOIN Categoria c ON pr.id_Categoria = c.id_Categoria
                LEFT JOIN Pago p_pago ON p_pago.id_Venta = dv.id_Venta;";

            using (var cmd = new MySqlCommand(sqlDetalle, conn))
            using (var reader = await cmd.ExecuteReaderAsync())
            {
                while (await reader.ReadAsync())
                {
                    int idVenta = reader["id_Venta"] != DBNull.Value ? Convert.ToInt32(reader["id_Venta"]) : 0;
                    string cat = reader["Categoria"]?.ToString() ?? "Sin categoría";
                    string met = reader["MetodoPago"]?.ToString() ?? "Sin pago";
                    int cant = reader["Cantidad"] != DBNull.Value ? Convert.ToInt32(reader["Cantidad"]) : 0;
                    decimal monto = reader["Monto"] != DBNull.Value ? Convert.ToDecimal(reader["Monto"]) : 0m;

                    montosReales.Add(monto);
                    cantidadesUnidades.Add(cant);
                    detalleProb.Add((idVenta, cat, met, monto));
                }
            }

            vm.TotalVentas = detalleProb.Select(x => x.idVenta).Distinct().Count();
            vm.TotalPagos = vm.FrecuenciasPago.Sum(x => x.Fi);

            if (montosReales.Count > 0)
            {
                var ordenados = montosReales.OrderBy(x => x).ToList();
                vm.Mediana = CalcularPercentil(ordenados, 0.50m);
                vm.Q1 = CalcularPercentil(ordenados, 0.25m);
                vm.Q2 = vm.Mediana;
                vm.Q3 = CalcularPercentil(ordenados, 0.75m);
                vm.Ric = vm.Q3 - vm.Q1;

                vm.Moda = montosReales
                    .GroupBy(x => x)
                    .OrderByDescending(g => g.Count())
                    .ThenBy(g => g.Key)
                    .First().Key;
            }

            if (cantidadesUnidades.Count > 0)
            {
                int totalU = cantidadesUnidades.Count;
                vm.FrecuenciasUnidades = cantidadesUnidades
                    .GroupBy(u => u)
                    .OrderBy(g => g.Key)
                    .Select(g => new FrecuenciaUnidadesFila
                    {
                        Unidades = g.Key,
                        Fi = g.Count(),
                        Porcentaje = Math.Round((decimal)g.Count() / totalU * 100m, 2)
                    })
                    .ToList();
            }

            if (detalleProb.Count > 0)
            {
                int n = detalleProb.Count;
                vm.CategoriaEventoA = vm.FrecuenciasCategoria.FirstOrDefault()?.Categoria ?? "Sin categoría";
                vm.MetodoEventoB = vm.FrecuenciasPago.FirstOrDefault()?.MetodoPago ?? "Sin pago";

                int nA = detalleProb.Count(x => x.categoria == vm.CategoriaEventoA);
                int nB = detalleProb.Count(x => x.metodoPago == vm.MetodoEventoB);
                int nC = detalleProb.Count(x => x.monto > vm.UmbralMontoC);
                int nAyC = detalleProb.Count(x => x.categoria == vm.CategoriaEventoA && x.monto > vm.UmbralMontoC);
                int nAyB = detalleProb.Count(x => x.categoria == vm.CategoriaEventoA && x.metodoPago == vm.MetodoEventoB);

                vm.ProbA = Math.Round((decimal)nA / n, 4);
                vm.ProbB = Math.Round((decimal)nB / n, 4);
                vm.ProbC = Math.Round((decimal)nC / n, 4);
                vm.ProbInterseccionAB = Math.Round((decimal)nAyB / n, 4);
                vm.ProdProbAyB = Math.Round(vm.ProbA * vm.ProbB, 4);
                vm.ProbUnionAB = Math.Round(vm.ProbA + vm.ProbB - vm.ProbInterseccionAB, 4);
                vm.ProbCondicionalCDadaA = nA > 0 ? Math.Round((decimal)nAyC / nA, 4) : 0m;
            }

            // Poisson real + serie para gráfica (k = 0..10)
            if (ventasPorHora.Count > 0)
            {
                vm.LambdaPoisson = Math.Round(ventasPorHora.Average(), 4);
                vm.ProbPoissonExactaK = Math.Round(PoissonPmf(vm.LambdaPoisson, vm.KPoisson), 4);

                double cdfMenorKMin = 0;
                for (int i = 0; i < vm.KMinPoisson; i++)
                    cdfMenorKMin += PoissonPmf(vm.LambdaPoisson, i);
                vm.ProbPoissonMayorIgualKMin = Math.Round(Math.Max(0, 1.0 - cdfMenorKMin), 4);

                int maxK = Math.Max(10, Math.Max(vm.KPoisson, vm.KMinPoisson) + 2);
                for (int k = 0; k <= maxK; k++)
                {
                    double p = Math.Round(PoissonPmf(vm.LambdaPoisson, k) * 100.0, 2);
                    vm.SeriePoisson.Add(new PuntoGrafica
                    {
                        Etiqueta = k.ToString(),
                        Valor = p,
                        Destacado = k == vm.KPoisson || k >= vm.KMinPoisson
                    });
                }
            }

            // Normal real + curva de densidad para gráfica
            vm.DiasConRecaudacion = recaudacionesDiarias.Count;
            if (recaudacionesDiarias.Count > 0)
            {
                vm.MuNormal = Math.Round(recaudacionesDiarias.Average(), 2);
                if (recaudacionesDiarias.Count > 1)
                {
                    double prom = recaudacionesDiarias.Average();
                    double sumaCuad = recaudacionesDiarias.Sum(d => Math.Pow(d - prom, 2));
                    vm.SigmaNormal = Math.Round(Math.Sqrt(sumaCuad / (recaudacionesDiarias.Count - 1)), 2);
                }

                if (vm.SigmaNormal > 0)
                {
                    vm.ZSuperior = Math.Round((vm.ValorYSuperior - vm.MuNormal) / vm.SigmaNormal, 4);
                    vm.ZInferior = Math.Round((vm.ValorYInferior - vm.MuNormal) / vm.SigmaNormal, 4);
                    vm.ProbNormalMayorYSup = Math.Round((1.0 - NormalCdf(vm.ZSuperior)) * 100.0, 2);
                    vm.ProbNormalMenorYInf = Math.Round(NormalCdf(vm.ZInferior) * 100.0, 2);
                    vm.Percentil90Normal = Math.Round(vm.MuNormal + 1.28155 * vm.SigmaNormal, 2);

                    double inicio = vm.MuNormal - 3.5 * vm.SigmaNormal;
                    double fin = vm.MuNormal + 3.5 * vm.SigmaNormal;
                    int pasos = 60;
                    double delta = (fin - inicio) / pasos;

                    for (int i = 0; i <= pasos; i++)
                    {
                        double y = inicio + i * delta;
                        vm.CurvaNormal.Add(new PuntoGrafica
                        {
                            Etiqueta = Math.Round(y, 0).ToString("0"),
                            Valor = Math.Round(NormalPdf(y, vm.MuNormal, vm.SigmaNormal), 6)
                        });
                    }
                }
            }

            return vm;
        }

        private static decimal CalcularPercentil(List<decimal> ordenados, decimal p)
        {
            if (ordenados.Count == 0) return 0m;
            if (ordenados.Count == 1) return ordenados[0];

            decimal pos = p * (ordenados.Count - 1);
            int idxInferior = (int)Math.Floor(pos);
            int idxSuperior = (int)Math.Ceiling(pos);
            decimal fraccion = pos - idxInferior;

            return Math.Round(ordenados[idxInferior] + fraccion * (ordenados[idxSuperior] - ordenados[idxInferior]), 2);
        }

        private static double PoissonPmf(double lambda, int k)
        {
            if (lambda < 0 || k < 0) return 0;
            return Math.Exp(-lambda) * Math.Pow(lambda, k) / Factorial(k);
        }

        private static double Factorial(int n)
        {
            double res = 1;
            for (int i = 2; i <= n; i++)
                res *= i;
            return res;
        }

        private static double NormalPdf(double x, double mu, double sigma)
        {
            if (sigma <= 0) return 0;
            double expPart = Math.Exp(-0.5 * Math.Pow((x - mu) / sigma, 2));
            return (1.0 / (sigma * Math.Sqrt(2.0 * Math.PI))) * expPart;
        }

        private static double NormalCdf(double z)
        {
            return 0.5 * (1.0 + Erf(z / Math.Sqrt(2.0)));
        }

        private static double Erf(double x)
        {
            double sign = x >= 0 ? 1.0 : -1.0;
            x = Math.Abs(x);

            double a1 = 0.254829592;
            double a2 = -0.284496736;
            double a3 = 1.421413741;
            double a4 = -1.453152027;
            double a5 = 1.061405429;
            double p = 0.3275911;

            double t = 1.0 / (1.0 + p * x);
            double y = 1.0 - (((((a5 * t + a4) * t) + a3) * t + a2) * t + a1) * t * Math.Exp(-x * x);
            return sign * y;
        }
    }
}