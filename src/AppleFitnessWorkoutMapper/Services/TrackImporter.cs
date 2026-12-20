// Copyright (c) Martin Costello, 2021. All rights reserved.
// Licensed under the Apache 2.0 license. See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using MartinCostello.AppleFitnessWorkoutMapper.Data;
using Microsoft.EntityFrameworkCore;

namespace MartinCostello.AppleFitnessWorkoutMapper.Services;

public sealed partial class TrackImporter(
    TrackParser parser,
    TracksContext context,
    ILogger<TrackImporter> logger)
{
    public async Task<int> ImportTracksAsync(CancellationToken cancellationToken = default)
    {
        Log.DeletingDatabase(logger);

        await context.Database.EnsureDeletedAsync(cancellationToken);

        Log.DeletedDatabase(logger);
        Log.CreatingDatabase(logger);

        await context.Database.EnsureCreatedAsync(cancellationToken);

        Log.CreatedDatabase(logger);
        Log.ImportingTracks(logger);

        var stopwatch = Stopwatch.StartNew();

        int count = 0;
        bool autoDetectChanges = context.ChangeTracker.AutoDetectChangesEnabled;

        try
        {
            // Only new entities are ever added, so there are no changes to detect
            context.ChangeTracker.AutoDetectChangesEnabled = false;

            // Use a single transaction so the import is atomic and is only flushed to disk once
            await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);

            await foreach (var track in parser.EnumerateTracksAsync(cancellationToken))
            {
                // Use time-ordered identifiers so that new rows are appended to the end of the primary
                // key indexes, rather than being inserted at random locations as the tables grow in size.
                var trackDB = new Track()
                {
                    Id = Guid.CreateVersion7(),
                    Name = track.Name,
                    Timestamp = track.Timestamp.UtcDateTime,
                };

                context.Tracks.Add(trackDB);

                foreach (var point in track.Points)
                {
                    var pointDB = new TrackPoint()
                    {
                        Id = Guid.CreateVersion7(),
                        Latitude = point.Latitude,
                        Longitude = point.Longitude,
                        Timestamp = point.Timestamp.UtcDateTime,
                        TrackId = trackDB.Id,
                    };

                    context.TrackPoints.Add(pointDB);
                }

                // Save each track as it is parsed and then stop tracking its entities so
                // that only the points for a single track are held in memory at any one time.
                await context.SaveChangesAsync(cancellationToken);
                context.ChangeTracker.Clear();

                count++;
            }

            await transaction.CommitAsync(cancellationToken);
        }
        finally
        {
            context.ChangeTracker.Clear();
            context.ChangeTracker.AutoDetectChangesEnabled = autoDetectChanges;
        }

        stopwatch.Stop();

        Log.ImportedTracks(logger, count, stopwatch.Elapsed);

        return count;
    }

    private static partial class Log
    {
        [LoggerMessage(8, LogLevel.Information, "Deleting existing database.")]
        public static partial void DeletingDatabase(ILogger logger);

        [LoggerMessage(9, LogLevel.Information, "Existing database deleted.")]
        public static partial void DeletedDatabase(ILogger logger);

        [LoggerMessage(10, LogLevel.Information, "Creating new database.")]
        public static partial void CreatingDatabase(ILogger logger);

        [LoggerMessage(11, LogLevel.Information, "Created new database.")]
        public static partial void CreatedDatabase(ILogger logger);

        [LoggerMessage(12, LogLevel.Information, "Importing tracks to database.")]
        public static partial void ImportingTracks(ILogger logger);

        [LoggerMessage(13, LogLevel.Information, "Imported {Count} track(s) to database in {Elapsed}.")]
        public static partial void ImportedTracks(ILogger logger, int count, TimeSpan elapsed);
    }
}
