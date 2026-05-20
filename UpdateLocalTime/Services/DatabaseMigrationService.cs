using Dapper;
using Microsoft.Extensions.Logging;
using System;
using System.Collections.Generic;
using System.Text;
using UpdateLocalTime.Data;
using UpdateLocalTime.Models;

namespace UpdateLocalTime.Services
{
    public class DatabaseMigrationService
    {
        private readonly IDbConnectionFactory _connectionFactory;
        private readonly ILogger<DatabaseMigrationService> _logger;

        public DatabaseMigrationService(IDbConnectionFactory connectionFactory, ILogger<DatabaseMigrationService> logger)
        {
            _connectionFactory = connectionFactory;
            _logger = logger;
        }

        public async Task AddLocalTimeColumnAsync()
        {
            const int batchSize = 1000;

            try
            {
                using var connection = _connectionFactory.CreateConnection();
                connection.Open();

                using var transaction = connection.BeginTransaction();

                try
                {
                    // Step 1: Check if column exists
                    bool columnExists = await connection.ExecuteScalarAsync<bool>(
                        @"SELECT COUNT(*) FROM INFORMATION_SCHEMA.COLUMNS 
                          WHERE TABLE_NAME = 'Location' AND COLUMN_NAME = 'LocalTime'",
                        transaction: transaction);

                    if (!columnExists)
                    {
                        _logger.LogInformation("Adding LocalTime column as nullable...");
                        await connection.ExecuteAsync(
                            "ALTER TABLE Location ADD LocalTime DATETIME NULL",
                            transaction: transaction);
                        _logger.LogInformation("Column added successfully");
                    }
                    else
                    {
                        _logger.LogInformation("LocalTime column already exists");
                    }

                    transaction.Commit();
                }
                catch
                {
                    transaction.Rollback();
                    throw;
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to add LocalTime column");
                throw;
            }

            // Step 2: Populate the column in batches
            await PopulateLocalTimeColumnInBatchesAsync(batchSize);
        }

        private async Task PopulateLocalTimeColumnInBatchesAsync(int batchSize)
        {
            using var connection = _connectionFactory.CreateConnection();
            connection.Open();

            // Get total count of records that need updating
            int totalRecords = await connection.ExecuteScalarAsync<int>(
                "SELECT COUNT(*) FROM Location WHERE LocalTime IS NULL");

            if (totalRecords == 0)
            {
                _logger.LogInformation("No records need updating. LocalTime column already populated.");
                return;
            }

            _logger.LogInformation($"Total records to update: {totalRecords}");

            int offset = 0;
            int batchNumber = 1;
            int totalUpdated = 0;

            while (offset < totalRecords)
            {
                try
                {
                    using var batchTransaction = connection.BeginTransaction();

                    try
                    {
                        // Get a batch of records
                        var locations = await connection.QueryAsync<Location>(
                            @"SELECT LocationId, RealTime, Country, LocalTime 
                              FROM Location 
                              WHERE LocalTime IS NULL
                              ORDER BY LocationId
                              OFFSET @Offset ROWS 
                              FETCH NEXT @BatchSize ROWS ONLY",
                            new { Offset = offset, BatchSize = batchSize },
                            transaction: batchTransaction);

                        if (!locations.Any())
                            break;

                        // Update each location in the batch
                        foreach (var location in locations)
                        {
                            // Calculate LocalTime based on Country
                            DateTime? localTime = CalculateLocalTimeFromCountry(location.RealTime, location.Country);

                            await connection.ExecuteAsync(
                                @"UPDATE Location 
                                  SET LocalTime = @LocalTime 
                                  WHERE LocationId = @LocationId",
                                new { location.LocationId, LocalTime = localTime },
                                transaction: batchTransaction);
                        }

                        batchTransaction.Commit();

                        totalUpdated += locations.Count();
                        _logger.LogInformation($"Batch {batchNumber} completed. Updated {locations.Count()} records. Total: {totalUpdated}/{totalRecords}");

                        batchNumber++;
                        offset += batchSize;

                        // Add a small delay to reduce database load
                        await Task.Delay(100);
                    }
                    catch (Exception ex)
                    {
                        batchTransaction.Rollback();
                        _logger.LogError(ex, $"Error in batch {batchNumber}. Rolling back this batch.");
                        throw;
                    }
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, $"Failed to process batch {batchNumber}");
                    throw;
                }
            }

            _logger.LogInformation($"Migration completed. Updated {totalUpdated} records.");
        }

        private DateTime? CalculateLocalTimeFromCountry(DateTime realTime, string? country)
        {
            if (realTime == DateTime.MinValue)
                return null;

            // Get timezone for the country
            var timeZone = GetTimeZoneForCountry(country);
            if (timeZone != null)
            {
                try
                {
                    // Convert UTC time to local time
                    return TimeZoneInfo.ConvertTimeFromUtc(realTime, timeZone);
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, $"Failed to convert time for country: {country}. Using RealTime as is.");
                    return realTime;
                }
            }

            // Default: return the same as RealTime (assume it's already local or UTC)
            return realTime;
        }

        private TimeZoneInfo? GetTimeZoneForCountry(string? country)
        {
            if (string.IsNullOrEmpty(country))
                return null;

            // Windows Time Zone IDs
            return country.ToLower().Trim() switch
            {
                // Australia - multiple time zones, using Eastern as default
                "australia" => TimeZoneInfo.FindSystemTimeZoneById("AUS Eastern Standard Time"),

                // Europe - Central European Time (CET/CEST)
                "czechia" => TimeZoneInfo.FindSystemTimeZoneById("Central European Standard Time"),
                "denmark" => TimeZoneInfo.FindSystemTimeZoneById("Central European Standard Time"),
                "france" => TimeZoneInfo.FindSystemTimeZoneById("Central European Standard Time"),
                "germany" => TimeZoneInfo.FindSystemTimeZoneById("Central European Standard Time"),
                "italy" => TimeZoneInfo.FindSystemTimeZoneById("Central European Standard Time"),
                "malta" => TimeZoneInfo.FindSystemTimeZoneById("Central European Standard Time"),
                "norway" => TimeZoneInfo.FindSystemTimeZoneById("Central European Standard Time"),
                "sweden" => TimeZoneInfo.FindSystemTimeZoneById("Central European Standard Time"),
                "switzerland" => TimeZoneInfo.FindSystemTimeZoneById("Central European Standard Time"),

                // Finland - Eastern European Time (EET/EEST)
                "finland" => TimeZoneInfo.FindSystemTimeZoneById("FLE Standard Time"),

                // Russia - multiple time zones, using Moscow as default
                "russia" => TimeZoneInfo.FindSystemTimeZoneById("Russian Standard Time"),

                // United Arab Emirates - Gulf Standard Time (no DST)
                "united arab emirates" => TimeZoneInfo.FindSystemTimeZoneById("Arabian Standard Time"),
                "uae" => TimeZoneInfo.FindSystemTimeZoneById("Arabian Standard Time"),

                // United Kingdom - GMT/BST
                "united kingdom" => TimeZoneInfo.FindSystemTimeZoneById("GMT Standard Time"),
                "uk" => TimeZoneInfo.FindSystemTimeZoneById("GMT Standard Time"),

                _ => null
            };
        }
    }
}
