using System.Runtime.CompilerServices;
using Autofac;
using CompanyName.MyMeetings.API;
using CompanyName.MyMeetings.ArchTests.SeedWork;
using Microsoft.AspNetCore.Mvc;
using NUnit.Framework;

namespace CompanyName.MyMeetings.ArchTests.Api
{
    /// <summary>
    /// Every module a controller depends on must be registered in the API container, otherwise its endpoints
    /// return 500 at runtime. IRegistrationsModule was never registered, so user registration always failed.
    /// </summary>
    [TestFixture]
    public class ControllerDependenciesTests : TestBase
    {
        [Test]
        public void EveryControllerDependency_IsRegisteredInTheApiContainer()
        {
            // The constructor reads appsettings files and configures logging; ConfigureContainer needs neither.
            var startup = (Startup)RuntimeHelpers.GetUninitializedObject(typeof(Startup));
            var containerBuilder = new ContainerBuilder();
            startup.ConfigureContainer(containerBuilder);
            using var container = containerBuilder.Build();

            var dependencies = ApiAssembly.GetTypes()
                .Where(type => type.IsSubclassOf(typeof(ControllerBase)) && !type.IsAbstract)
                .SelectMany(controller => controller.GetConstructors()
                    .SelectMany(constructor => constructor.GetParameters())
                    .Select(parameter => (Controller: controller.Name, Dependency: parameter.ParameterType)))
                .ToList();

            Assert.That(dependencies, Is.Not.Empty);
            Assert.That(
                dependencies.Where(x => !container.IsRegistered(x.Dependency)).Select(x => $"{x.Controller}: {x.Dependency.Name}"),
                Is.Empty);
        }
    }
}
