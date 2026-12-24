using System;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using NUnit.Framework;

namespace PlayerTvPC.Tests
{
    public static class UnitTestRunner
    {
        public static async Task<int> RunAllTestsAsync()
        {
            var testTypes = Assembly.GetExecutingAssembly()
                .GetTypes()
                .Where(t => t.GetCustomAttribute<TestFixtureAttribute>() != null)
                .OrderBy(t => t.Name)
                .ToList();

            int passed = 0;
            int failed = 0;

            var logs = new System.Collections.Generic.List<string>();
            void Log(string line)
            {
                Console.WriteLine(line);
                logs.Add(line);
            }

            Log("======================================================================");
            Log("           EJECUTOR DE PRUEBAS UNITARIAS - PLAYER TV PC               ");
            Log("======================================================================");

            foreach (var type in testTypes)
            {
                var instance = Activator.CreateInstance(type);
                var testMethods = type.GetMethods()
                    .Where(m => m.GetCustomAttribute<TestAttribute>() != null)
                    .OrderBy(m => m.Name)
                    .ToList();

                foreach (var method in testMethods)
                {
                    try
                    {
                        var result = method.Invoke(instance, null);
                        if (result is Task t)
                        {
                            await t;
                        }
                        Log($"[PASO] {type.Name}.{method.Name}");
                        passed++;
                    }
                    catch (Exception ex)
                    {
                        var inner = ex.InnerException ?? ex;
                        Log($"[FALLO] {type.Name}.{method.Name}: {inner.Message}");
                        failed++;
                    }
                }
            }

            Log("----------------------------------------------------------------------");
            Log($"RESULTADO FINAL: {passed} superadas, {failed} fallidas de {passed + failed} pruebas.");
            Log("======================================================================");

            try
            {
                var resultsPath = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "test_results.txt");
                System.IO.File.WriteAllLines(resultsPath, logs);
            }
            catch { }

            return failed;
        }
    }
}
