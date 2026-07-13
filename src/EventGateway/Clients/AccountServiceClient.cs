using System.Net;
using System.Net.Http.Json;
using Polly.CircuitBreaker;
using Polly.Timeout;

namespace EventGateway.Clients;

public class AccountServiceClient(HttpClient httpClient, ILogger<AccountServiceClient> logger)
{
    public async Task<AccountTransactionResult> ApplyTransactionAsync(
        string accountId, ApplyAccountTransactionRequest request, CancellationToken ct)
    {
        try
        {
            var response = await httpClient.PostAsJsonAsync($"/accounts/{accountId}/transactions", request, ct);
            response.EnsureSuccessStatusCode();
            var result = await response.Content.ReadFromJsonAsync<AccountTransactionResult>(cancellationToken: ct);
            return result ?? throw new AccountServiceUnavailableException("Account Service returned an empty response.");
        }
        catch (BrokenCircuitException ex)
        {
            logger.LogWarning(ex, "Account Service circuit breaker is open, rejecting call for account {AccountId}", accountId);
            throw new AccountServiceUnavailableException("Account Service circuit breaker is open — too many recent failures.", ex);
        }
        catch (TimeoutRejectedException ex)
        {
            logger.LogWarning(ex, "Account Service call timed out for account {AccountId}", accountId);
            throw new AccountServiceUnavailableException("Account Service request timed out.", ex);
        }
        catch (HttpRequestException ex)
        {
            logger.LogWarning(ex, "Account Service call failed for account {AccountId}", accountId);
            throw new AccountServiceUnavailableException("Account Service is unreachable.", ex);
        }
        catch (TaskCanceledException ex) when (!ct.IsCancellationRequested)
        {
            logger.LogWarning(ex, "Account Service call timed out for account {AccountId}", accountId);
            throw new AccountServiceUnavailableException("Account Service request timed out.", ex);
        }
    }

    public async Task<AccountBalanceResult?> GetBalanceAsync(string accountId, CancellationToken ct)
    {
        try
        {
            var response = await httpClient.GetAsync($"/accounts/{accountId}/balance", ct);
            if (response.StatusCode == HttpStatusCode.NotFound) return null;
            response.EnsureSuccessStatusCode();
            return await response.Content.ReadFromJsonAsync<AccountBalanceResult>(cancellationToken: ct);
        }
        catch (BrokenCircuitException ex)
        {
            logger.LogWarning(ex, "Account Service circuit breaker is open, rejecting balance lookup for account {AccountId}", accountId);
            throw new AccountServiceUnavailableException("Account Service circuit breaker is open — too many recent failures.", ex);
        }
        catch (TimeoutRejectedException ex)
        {
            logger.LogWarning(ex, "Account Service balance lookup timed out for account {AccountId}", accountId);
            throw new AccountServiceUnavailableException("Account Service request timed out.", ex);
        }
        catch (HttpRequestException ex)
        {
            logger.LogWarning(ex, "Account Service balance lookup failed for account {AccountId}", accountId);
            throw new AccountServiceUnavailableException("Account Service is unreachable.", ex);
        }
        catch (TaskCanceledException ex) when (!ct.IsCancellationRequested)
        {
            logger.LogWarning(ex, "Account Service balance lookup timed out for account {AccountId}", accountId);
            throw new AccountServiceUnavailableException("Account Service request timed out.", ex);
        }
    }
}
