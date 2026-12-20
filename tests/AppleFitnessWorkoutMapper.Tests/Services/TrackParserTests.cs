// Copyright (c) Martin Costello, 2021. All rights reserved.
// Licensed under the Apache 2.0 license. See the LICENSE file in the project root for full license information.

using MartinCostello.AppleFitnessWorkoutMapper.Models;
using Microsoft.Extensions.Logging;

namespace MartinCostello.AppleFitnessWorkoutMapper.Services;

public class TrackParserTests(ITestOutputHelper outputHelper)
{
    private const string ValidTrack = """
        <?xml version="1.0" encoding="UTF-8"?>
        <gpx version="1.1" creator="Tests" xmlns="http://www.topografix.com/GPX/1/1">
          <trk>
            <name>Track</name>
            <trkseg>
              <trkpt lon="-0.5" lat="1.5"><time>2021-05-06T07:00:00Z</time></trkpt>
              <trkpt lon="-0.5" lat="1.5"><time>not-a-time</time></trkpt>
              <trkpt lon="-0.5" lat="1.5"><time>2021-05-06T07:00:02Z</time></trkpt>
              <trkpt lon="-0.5" lat="1.5"><time>2021-05-06T07:00:03Z</time></trkpt>
            </trkseg>
          </trk>
        </gpx>
        """;

    [Fact]
    public async Task Can_Parse_Track_Points_From_Disk()
    {
        // Arrange
        var target = CreateTarget();

        // Act
        var actual = await target.GetTracksAsync(TestContext.Current.CancellationToken);

        // Assert
        actual.ShouldNotBeNull();
        actual.ShouldNotBeEmpty();
        actual.Count.ShouldBe(2);

        var track = actual[0];

        track.ShouldNotBeNull();
        track.Name.ShouldBe("Route 1");
        track.Timestamp.ShouldBe(new DateTimeOffset(2021, 05, 04, 11, 25, 35, TimeSpan.Zero));

        track.Points.ShouldNotBeNull();
        track.Points.ShouldNotBeEmpty();
        track.Points.Count.ShouldBe(2);

        var point = track.Points[0];

        point.ShouldNotBeNull();
        point.Latitude.ShouldBe(51.5080900);
        point.Longitude.ShouldBe(-0.1285907);
        point.Timestamp.ShouldBe(new DateTimeOffset(2021, 05, 04, 11, 25, 35, TimeSpan.Zero));

        point = track.Points[1];

        point.ShouldNotBeNull();
        point.Latitude.ShouldBe(51.5013640);
        point.Longitude.ShouldBe(-0.1440787);
        point.Timestamp.ShouldBe(new DateTimeOffset(2021, 05, 04, 11, 45, 12, TimeSpan.Zero));

        track = actual[1];

        track.ShouldNotBeNull();
        track.Name.ShouldBe("Route 2 (Evening)");
        track.Timestamp.ShouldBe(new DateTimeOffset(2021, 05, 05, 11, 25, 35, TimeSpan.Zero));

        track.Points.ShouldNotBeNull();
        track.Points.ShouldNotBeEmpty();
        track.Points.Count.ShouldBe(2);

        point = track.Points[0];

        point.ShouldNotBeNull();
        point.Latitude.ShouldBe(51.5013640);
        point.Longitude.ShouldBe(-0.1440787);
        point.Timestamp.ShouldBe(new DateTimeOffset(2021, 05, 05, 11, 25, 35, TimeSpan.Zero));

        point = track.Points[1];

        point.ShouldNotBeNull();
        point.Latitude.ShouldBe(51.5080900);
        point.Longitude.ShouldBe(-0.1285907);
        point.Timestamp.ShouldBe(new DateTimeOffset(2021, 05, 05, 11, 45, 12, TimeSpan.Zero));
    }

    [Fact]
    public async Task Ignores_Invalid_Tracks_And_Points()
    {
        // Arrange
        var directory = Directory.CreateTempSubdirectory("track-parser-tests-");

        try
        {
            const string Header = """
                <?xml version="1.0" encoding="UTF-8"?>
                <gpx version="1.1" creator="Tests" xmlns="http://www.topografix.com/GPX/1/1" xmlns:other="https://example.com/other">
                """;

            string valid = Header + """
                  <metadata><name>Not the track name</name><time>2021-01-01T00:00:00Z</time></metadata>
                  <trk>
                    <name>Morning <![CDATA[Run]]></name>
                    <trkseg>
                      <trkpt lon="not-a-number" lat="1.5"><time>2021-05-06T07:00:00Z</time></trkpt>
                      <trkpt lon="-0.5" lat="not-a-number"><time>2021-05-06T07:00:01Z</time></trkpt>
                      <trkpt lon="-0.5" lat="1.5"><time>not-a-time</time></trkpt>
                      <trkpt lon="-0.5" lat="1.5"><ele>1</ele></trkpt>
                      <trkpt lon="-0.5" lat="1.5"><time/></trkpt>
                      <trkpt lon="-0.5" lat="1.5"/>
                      <trkpt lat="1.5"><time>2021-05-06T07:00:02Z</time></trkpt>
                      <trkpt lon="-0.5" lat="1.5">
                        <other:time>2020-01-01T00:00:00Z</other:time>
                        <name>Not the track name either</name>
                        <time>
                          2021-05-06T08:00:03+01:00
                        </time>
                        <time>2022-02-02T02:02:02Z</time>
                      </trkpt>
                    </trkseg>
                    <trkpt lon="9" lat="9"><time>2021-05-06T07:00:04Z</time></trkpt>
                    <trkseg/>
                    <trkseg>
                      <trkpt lon="-0.25" lat="1.75"><time>2021-05-06T07:00:05Z</time></trkpt>
                    </trkseg>
                  </trk>
                  <trkseg>
                    <trkpt lon="8" lat="8"><time>2021-05-06T07:00:06Z</time></trkpt>
                  </trkseg>
                </gpx>
                """;

            string unnamed = Header + """
                  <trk>
                    <trkseg>
                      <trkpt lon="2.5" lat="3.5"><time>2021-05-07T07:00:00Z</time></trkpt>
                    </trkseg>
                  </trk>
                </gpx>
                """;

            string truncated = Header + """
                  <trk>
                    <name>Truncated</name>
                    <trkseg>
                      <trkpt lon="-0.5" lat="1.5"><time>2021-05-08T07:00:00Z</time></trkpt>
                """;

            string noPoints = Header + """
                  <trk><name>No points</name><trkseg></trkseg></trk>
                </gpx>
                """;

            await WriteAsync("valid.gpx", valid);
            await WriteAsync("unnamed.gpx", unnamed);
            await WriteAsync("truncated.gpx", truncated);
            await WriteAsync("no-points.gpx", noPoints);
            await WriteAsync("empty.gpx", string.Empty);
            await WriteAsync("ignored.txt", "Not a GPX file");

            var target = CreateTarget(directory.FullName);

            // Act
            var actual = await target.GetTracksAsync(TestContext.Current.CancellationToken);

            // Assert
            actual.ShouldNotBeNull();
            actual.Count.ShouldBe(2);

            var track = actual[0];

            track.Name.ShouldBe("Morning Run");
            track.Timestamp.ShouldBe(new DateTimeOffset(2021, 05, 06, 07, 00, 03, TimeSpan.Zero));
            track.Points.Count.ShouldBe(2);

            track.Points[0].Latitude.ShouldBe(1.5);
            track.Points[0].Longitude.ShouldBe(-0.5);
            track.Points[0].Timestamp.ShouldBe(new DateTimeOffset(2021, 05, 06, 07, 00, 03, TimeSpan.Zero));

            track.Points[1].Latitude.ShouldBe(1.75);
            track.Points[1].Longitude.ShouldBe(-0.25);
            track.Points[1].Timestamp.ShouldBe(new DateTimeOffset(2021, 05, 06, 07, 00, 05, TimeSpan.Zero));

            track = actual[1];

            track.Name.ShouldBe(string.Empty);
            track.Timestamp.ShouldBe(new DateTimeOffset(2021, 05, 07, 07, 00, 00, TimeSpan.Zero));
            track.Points.Count.ShouldBe(1);

            track.Points[0].Latitude.ShouldBe(3.5);
            track.Points[0].Longitude.ShouldBe(2.5);
            track.Points[0].Timestamp.ShouldBe(new DateTimeOffset(2021, 05, 07, 07, 00, 00, TimeSpan.Zero));
        }
        finally
        {
            directory.Delete(recursive: true);
        }

        async Task WriteAsync(string fileName, string content)
            => await File.WriteAllTextAsync(Path.Combine(directory.FullName, fileName), content, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task Throws_If_Track_Cannot_Be_Opened()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        var directory = Directory.CreateTempSubdirectory("track-parser-tests-");

        try
        {
            string fileName = Path.Combine(directory.FullName, "locked.gpx");
            await File.WriteAllTextAsync(fileName, ValidTrack, cancellationToken);

            var target = CreateTarget(directory.FullName);

            // Act and Assert
            await using (new FileStream(fileName, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            {
                await Should.ThrowAsync<IOException>(() => target.GetTracksAsync(cancellationToken));
            }

            // Act
            var actual = await target.GetTracksAsync(cancellationToken);

            // Assert
            actual.ShouldHaveSingleItem().Points.Count.ShouldBe(3);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task Stops_Parsing_Track_When_Cancelled()
    {
        // Arrange
        var directory = Directory.CreateTempSubdirectory("track-parser-tests-");

        try
        {
            await File.WriteAllTextAsync(
                Path.Combine(directory.FullName, "track.gpx"),
                ValidTrack,
                TestContext.Current.CancellationToken);

            using var cts = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

            // Cancel part-way through the file when the invalid point is logged
            var logger = new CallbackLogger((level) =>
            {
                if (level is LogLevel.Warning)
                {
                    cts.Cancel();
                }
            });

            var options = Microsoft.Extensions.Options.Options.Create(new ApplicationOptions() { DataDirectory = directory.FullName });
            var target = new TrackParser(options, logger);

            // Act and Assert
            await Should.ThrowAsync<OperationCanceledException>(() => target.GetTracksAsync(cts.Token));
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    private TrackParser CreateTarget(string? dataDirectory = null)
    {
        string? thisDirectory = Path.GetDirectoryName(GetType().Assembly.Location);

        var application = new ApplicationOptions()
        {
            DataDirectory = dataDirectory ?? Path.Combine(thisDirectory!, "App_Data"),
        };

        var options = Microsoft.Extensions.Options.Options.Create(application);
        var logger = outputHelper.ToLogger<TrackParser>();

        return new TrackParser(options, logger);
    }

    private sealed class CallbackLogger(Action<LogLevel> callback) : ILogger<TrackParser>
    {
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter) => callback(logLevel);
    }
}
