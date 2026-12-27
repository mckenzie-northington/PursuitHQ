using System.Xml.Linq;
using Microsoft.AspNetCore.DataProtection.Repositories;
using Microsoft.EntityFrameworkCore;
using PursuitHQ.API.Data;
using PursuitHQ.API.Models;

namespace PursuitHQ.API.Services
{
    /// <summary>Keeps ASP.NET's signing keys in the database.</summary>
    public class DataProtectionKeyStore : IXmlRepository
    {
        private readonly IServiceScopeFactory _scopes;

        public DataProtectionKeyStore(IServiceScopeFactory scopes) => _scopes = scopes;

        public IReadOnlyCollection<XElement> GetAllElements()
        {
            using var scope = _scopes.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

            return db.DataProtectionKeys.AsNoTracking()
                .Select(k => k.Xml).ToList()
                .Select(XElement.Parse).ToList();
        }

        public void StoreElement(XElement element, string friendlyName)
        {
            using var scope = _scopes.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

            db.DataProtectionKeys.Add(new DataProtectionKey { Xml = element.ToString(SaveOptions.DisableFormatting) });
            db.SaveChanges();
        }
    }
}
