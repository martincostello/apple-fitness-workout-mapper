// Copyright (c) Martin Costello, 2021. All rights reserved.
// Licensed under the Apache 2.0 license. See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using MartinCostello.AppleFitnessWorkoutMapper.Data;
using Microsoft.EntityFrameworkCore;

namespace MartinCostello.AppleFitnessWorkoutMapper.Services;

public class TrackService(TracksContext context)
{
    public async Task<DateTime?> GetLatestTrackAsync(CancellationToken cancellationToken = default)
    {
        await EnsureDatabaseAsync(cancellationToken);
        return await context.Tracks.MaxAsync((p) => (DateTime?)p.Timestamp, cancellationToken);
    }

    public async Task<int> GetTrackCountAsync(CancellationToken cancellationToken = default)
    {
        await EnsureDatabaseAsync(cancellationToken);

        return await context.Tracks.CountAsync(cancellationToken);
    }

    public async IAsyncEnumerable<Models.Track> GetTracksAsync(
        DateTimeOffset? since = null,
        DateTimeOffset? until = null,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        await EnsureDatabaseAsync(cancellationToken);

        var notBefore = (since ?? DateTimeOffset.MinValue).UtcDateTime;
        var notAfter = (until ?? DateTimeOffset.MaxValue).UtcDateTime;

        // The entities are only read, never updated, so do not track them
        var tracks = await context.Tracks
            .AsNoTracking()
            .Where((p) => p.Timestamp > notBefore)
            .Where((p) => p.Timestamp < notAfter)
            .OrderBy((p) => p.Timestamp)
            .ToListAsync(cancellationToken);

        // Return each track as it is loaded so that the points for
        // all of the tracks do not need to be held in memory at once.
        foreach (var track in tracks)
        {
            var trackModel = new Models.Track()
            {
                Name = track.Name,
                Timestamp = new DateTimeOffset(track.Timestamp, TimeSpan.Zero),
            };

            // Only select the columns that are needed to build the model
            var points = context.TrackPoints
                .AsNoTracking()
                .Where((p) => p.TrackId == track.Id)
                .OrderBy((p) => p.Timestamp)
                .Select((p) => new { p.Latitude, p.Longitude, p.Timestamp })
                .AsAsyncEnumerable()
                .WithCancellation(cancellationToken);

            await foreach (var point in points)
            {
                var pointModel = new Models.TrackPoint()
                {
                    Latitude = point.Latitude,
                    Longitude = point.Longitude,
                    Timestamp = new DateTimeOffset(point.Timestamp, TimeSpan.Zero),
                };

                trackModel.Points.Add(pointModel);
            }

            yield return trackModel;
        }
    }

    private async Task EnsureDatabaseAsync(CancellationToken cancellationToken)
        => await context.Database.EnsureCreatedAsync(cancellationToken);
}
