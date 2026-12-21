using ASPCoreFirstApp.Data;
using ASPCoreFirstApp.Models;
using ASPCoreFirstApp.Repositories;
using ASPCoreFirstApp.ViewModels;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;

namespace ASPCoreFirstApp.Services;

public interface ICustomerService
{
    Task<List<CustomerListItemVM>> GetListAsync();
    Task<List<SelectListItem>> GetMembershipOptionsAsync();
    Task CreateAsync(Customer customer);
    /// <summary>Creates the Customer linked to a newly registered user and returns its id.</summary>
    Task<int> CreateForUserAsync(string name, string? email);
}

public class CustomerService : ICustomerService
{
    public const int DefaultMembershipTypeId = 1; // Standard

    private readonly IGenericRepository<Customer> _customers;
    private readonly IGenericRepository<MembershipType> _memberships;
    private readonly IUnitOfWork<RentalDbContext> _uow;

    public CustomerService(IGenericRepository<Customer> customers, IGenericRepository<MembershipType> memberships,
        IUnitOfWork<RentalDbContext> uow)
    {
        _customers = customers;
        _memberships = memberships;
        _uow = uow;
    }

    public Task<List<CustomerListItemVM>> GetListAsync() =>
        _customers.Query().AsNoTracking()
            .OrderBy(c => c.Name)
            .Select(c => new CustomerListItemVM
            {
                Id = c.Id,
                Name = c.Name,
                Email = c.Email,
                MembershipName = c.MembershipType!.Name,
                DiscountPercent = c.MembershipType.DiscountPercent
            })
            .ToListAsync();

    public Task<List<SelectListItem>> GetMembershipOptionsAsync() =>
        _memberships.Query().AsNoTracking()
            .Select(m => new SelectListItem { Text = m.Name, Value = m.Id.ToString() })
            .ToListAsync();

    public async Task CreateAsync(Customer customer)
    {
        await _customers.AddAsync(customer);
        await _uow.SaveChangesAsync();
    }

    public async Task<int> CreateForUserAsync(string name, string? email)
    {
        var customer = new Customer { Name = name, Email = email, MembershipTypeId = DefaultMembershipTypeId };
        await _customers.AddAsync(customer);
        await _uow.SaveChangesAsync();
        return customer.Id;
    }
}
