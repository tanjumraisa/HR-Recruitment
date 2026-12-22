using HR.DataAccess.Interface;
using HR.Entities;
using HR.Facade.Interface;
using HR.Framework;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Identity;

namespace HR.Facade.Implementation
{
    public class UserFacade : IUserFacade
    {
        private readonly IUserRepository _repo;
        private readonly ICandidateRepository _candidateRepo;
        private readonly PasswordHasher<User> _hasher = new();

        public UserFacade(IUserRepository repo, ICandidateRepository candidateRepo)
        {
            _repo = repo;
            _candidateRepo = candidateRepo;
        }

        public async Task<List<User>> GetUsersAsync()
        {
            return await _repo.GetAllAsync();
        }

        public async Task<User?> GetUserByIdAsync(int id)
        {
            return await _repo.GetByIdAsync(id);
        }

        public async Task AddUserAsync(User entity)
        {
            ArgumentNullException.ThrowIfNull(entity);
            var e = entity;
            await ValidateAsync(e, null);
            e.PasswordHash = _hasher.HashPassword(e, e.PasswordHash); // PasswordHash holds the plain password only until here
            await _repo.AddAsync(e);
        }

        public async Task<bool> UpdateUserAsync(User entity)
        {
            ArgumentNullException.ThrowIfNull(entity);
            var e = entity;
            var existing = await _repo.GetByIdAsync(e.UserId);
            if (existing == null) return false;

            await ValidateAsync(e, existing);
            e.PasswordHash = existing.PasswordHash; e.CreatedAt = existing.CreatedAt;
            await _repo.UpdateAsync(e);
            return true;
        }

        public async Task<bool> DeleteUserAsync(int id)
        {
            var existing = await _repo.GetByIdAsync(id);
            if (existing == null) return false;

            try
            {
                return await _repo.DeleteAsync(id);
            }
            catch (DbUpdateException)
            {
                throw new BusinessException("This record is used by other data and cannot be deleted.");
            }
        }

        private async Task ValidateAsync(User e, User? existing)
        {
            if (string.IsNullOrWhiteSpace(e.FullName)) throw new BusinessException("Full name is required.");
            if (string.IsNullOrWhiteSpace(e.Email) || !e.Email.Contains('@')) throw new BusinessException("A valid email is required.");
            e.Email = e.Email.Trim().ToLowerInvariant();
            var found = await _repo.GetByEmailAsync(e.Email);
            if (found != null && found.UserId != e.UserId) throw new BusinessException("This email is already registered.");
            if (existing == null && (string.IsNullOrEmpty(e.PasswordHash) || e.PasswordHash.Length < 8))
                throw new BusinessException("Password must be at least 8 characters.");
        }

        public async Task<User> RegisterCandidateAsync(string fullName, string email, string? phone, string password)
        {
            var user = new User
            {
                FullName = fullName,
                Email = email,
                PhoneNumber = phone,
                PasswordHash = password,
                RoleId = RoleIds.Candidate
            };
            await AddUserAsync(user);

            await _candidateRepo.AddAsync(new Candidate
            {
                UserId = user.UserId,
                FullName = user.FullName,
                Email = user.Email,
                Phone = user.PhoneNumber
            });
            return user;
        }

        // Admin tool for demos:
        //  - every demo candidate (e-mail ending @demo.hr) gets a short e-mail = first name only, e.g. "nafisa@demo.hr"
        //    (nafisa2@demo.hr if the name is taken);
        //  - every candidate without a login gets an account (role Candidate) with the given demo password.
        public async Task<List<(string Name, string Email)>> CreateCandidateLoginsAsync(string password)
        {
            if (string.IsNullOrEmpty(password) || password.Length < 8) throw new BusinessException("Password must be at least 8 characters.");
            var users = await _repo.GetAllAsync();
            var userEmails = users.Select(u => u.Email.ToLowerInvariant()).ToHashSet();
            var candidates = await _candidateRepo.GetAllAsync();
            var candidateEmails = candidates.Select(c => c.Email.ToLowerInvariant()).ToHashSet();
            var shortForm = new System.Text.RegularExpressions.Regex(@"^[a-z]+\d*@demo\.hr$");
            var result = new List<(string Name, string Email)>();

            foreach (var c in candidates)
            {
                var old = c.Email.ToLowerInvariant();
                var email = old;
                if (old.EndsWith("@demo.hr") && !shortForm.IsMatch(old))
                {
                    var first = new string(old.Split('@')[0].Split('.')[0].Where(char.IsLetter).ToArray());
                    if (first.Length == 0) first = "candidate";
                    email = first + "@demo.hr";
                    for (var n = 2; (userEmails.Contains(email) && !(c.UserId != null && users.Any(u => u.UserId == c.UserId && u.Email.Equals(email, StringComparison.OrdinalIgnoreCase))))
                                    || (candidateEmails.Contains(email) && email != old); n++)
                        email = $"{first}{n}@demo.hr";
                }

                if (c.UserId == null)
                {
                    if (userEmails.Contains(email)) continue;     // that e-mail already belongs to another account
                    var user = new User { FullName = c.FullName, Email = email, PhoneNumber = c.Phone, PasswordHash = password, RoleId = RoleIds.Candidate };
                    await AddUserAsync(user);                     // password is hashed here
                    c.UserId = user.UserId;
                    userEmails.Add(email);
                }
                else if (email != old)
                {
                    var user = users.FirstOrDefault(u => u.UserId == c.UserId);
                    if (user == null || user.RoleId != RoleIds.Candidate) continue;   // never touch staff accounts
                    userEmails.Remove(user.Email.ToLowerInvariant());
                    user.Email = email;
                    await _repo.UpdateAsync(user);
                    userEmails.Add(email);
                }
                else continue;

                c.Email = email;
                await _candidateRepo.UpdateAsync(c);
                candidateEmails.Remove(old); candidateEmails.Add(email);
                result.Add((c.FullName, email));
            }
            return result;
        }

        public async Task<User?> AuthenticateAsync(string email, string password)
        {
            var user = await _repo.GetByEmailAsync((email ?? string.Empty).Trim().ToLowerInvariant());
            if (user == null || !user.IsActive) return null;

            var result = _hasher.VerifyHashedPassword(user, user.PasswordHash, password ?? string.Empty);
            return result == PasswordVerificationResult.Failed ? null : user;
        }

        // Admin tool: resets the password of every user with the Employee role (Admin / HR / candidates are not touched).
        // useEmail = true -> each employee's password becomes his own e-mail (e.g. rahim.uddin@demo.hr), handy for demos.
        public async Task<int> ResetEmployeePasswordsAsync(string? newPassword, bool useEmail = false)
        {
            newPassword = (newPassword ?? string.Empty).Trim();
            if (!useEmail && (newPassword.Length < 8 || !newPassword.Any(char.IsLetter) || !newPassword.Any(char.IsDigit)))
                throw new BusinessException("The new password must be at least 8 characters and contain letters and numbers.");

            var count = 0;
            foreach (var user in (await _repo.GetAllAsync()).Where(u => u.RoleId == RoleIds.Employee))
            {
                var plain = useEmail ? user.Email.Trim().ToLowerInvariant() : newPassword;
                user.PasswordHash = _hasher.HashPassword(user, plain);   // stored as a hash, never plain text
                await _repo.UpdateAsync(user);
                count++;
            }
            return count;
        }

        // Admin tool: same password for every Candidate-role user (demo). Staff accounts are not touched.
        public async Task<int> ResetCandidatePasswordsAsync(string newPassword)
        {
            newPassword = (newPassword ?? string.Empty).Trim();
            if (newPassword.Length < 8 || !newPassword.Any(char.IsLetter) || !newPassword.Any(char.IsDigit))
                throw new BusinessException("The new password must be at least 8 characters and contain letters and numbers.");

            var count = 0;
            foreach (var user in (await _repo.GetAllAsync()).Where(u => u.RoleId == RoleIds.Candidate))
            {
                user.PasswordHash = _hasher.HashPassword(user, newPassword);   // stored as a hash
                await _repo.UpdateAsync(user);
                count++;
            }
            return count;
        }

        // Admin tool: moves every employee e-mail to another domain, e.g. rahim.uddin@demo.hr -> rahim.uddin@company.com
        public async Task<int> ChangeEmployeeEmailDomainAsync(string domain)
        {
            domain = (domain ?? string.Empty).Trim().TrimStart('@').ToLowerInvariant();
            if (!System.Text.RegularExpressions.Regex.IsMatch(domain, @"^[a-z0-9-]+(\.[a-z0-9-]+)+$"))
                throw new BusinessException("Enter a valid domain, for example company.com");

            var all = await _repo.GetAllAsync();
            var taken = all.Select(u => u.Email.ToLowerInvariant()).ToHashSet();
            var count = 0;
            foreach (var user in all.Where(u => u.RoleId == RoleIds.Employee))
            {
                var local = user.Email.Split('@')[0];
                var email = $"{local}@{domain}";
                if (email == user.Email.ToLowerInvariant()) continue;
                if (taken.Contains(email)) throw new BusinessException($"{email} is already used by another account.");
                taken.Remove(user.Email.ToLowerInvariant());
                taken.Add(email);
                user.Email = email;
                await _repo.UpdateAsync(user);
                count++;
            }
            return count;
        }

        public async Task EnsureAdminAsync(string fullName, string email, string password)
        {
            var existingAdmin = await _repo.GetByEmailAsync(email.Trim().ToLowerInvariant());
            if (existingAdmin != null)
            {
                // Keep the admin's display name in step with appsettings.json (SeedAdmin:FullName).
                if (!string.IsNullOrWhiteSpace(fullName) && existingAdmin.FullName != fullName.Trim())
                {
                    existingAdmin.FullName = fullName.Trim();
                    await _repo.UpdateAsync(existingAdmin);
                }
                return;
            }

            await AddUserAsync(new User
            {
                FullName = fullName,
                Email = email,
                PasswordHash = password,
                RoleId = RoleIds.Admin
            });
        }
    }
}
