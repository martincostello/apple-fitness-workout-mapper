// Copyright (c) Martin Costello, 2021. All rights reserved.
// Licensed under the Apache 2.0 license. See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Xml;
using MartinCostello.AppleFitnessWorkoutMapper.Models;
using Microsoft.Extensions.Options;

namespace MartinCostello.AppleFitnessWorkoutMapper.Services;

public sealed partial class TrackParser(
    IOptions<ApplicationOptions> options,
    ILogger<TrackParser> logger)
{
    private const string GpxNamespace = "http://www.topografix.com/GPX/1/1";

    private static readonly FileStreamOptions FileStreamOptions = new()
    {
        Access = FileAccess.Read,
        Mode = FileMode.Open,
        Options = FileOptions.Asynchronous | FileOptions.SequentialScan,
        Share = FileShare.Read,
    };

    private static readonly XmlReaderSettings ReaderSettings = new()
    {
        Async = true,
        DtdProcessing = DtdProcessing.Ignore,
        IgnoreComments = true,
        IgnoreProcessingInstructions = true,
        IgnoreWhitespace = true,
    };

    private readonly ApplicationOptions _options = options.Value;

    public async Task<IList<Track>> GetTracksAsync(CancellationToken cancellationToken = default)
    {
        var result = new List<Track>();

        await foreach (var track in EnumerateTracksAsync(cancellationToken))
        {
            result.Add(track);
        }

        result.Sort(static (x, y) => x.Timestamp.CompareTo(y.Timestamp));

        return result;
    }

    public async IAsyncEnumerable<Track> EnumerateTracksAsync([EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        string path = _options.DataDirectory;

        Log.ParsingTrackData(logger, path);

        int count = 0;

        foreach (string fileName in Directory.EnumerateFiles(path, "*.gpx"))
        {
            cancellationToken.ThrowIfCancellationRequested();

            var track = await TryLoadTrackAsync(fileName, cancellationToken);

            if (track is not null)
            {
                count++;
                yield return track;
            }
        }

        Log.ParsedTrackData(logger, count, path);
    }

    private static bool TryParseTimestamp(string? value, out DateTimeOffset timestamp)
        => DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal, out timestamp);

    private async Task<Track?> TryLoadTrackAsync(
        string fileName,
        CancellationToken cancellationToken)
    {
        var result = new Track();

        // Only invalid XML causes the file to be ignored. Any failure to open or read
        // the file is not handled so that an import does not silently skip any tracks.
        using var stream = new FileStream(fileName, FileStreamOptions);

        try
        {
            using var reader = XmlReader.Create(stream, ReaderSettings);

            await ReadTrackAsync(reader, fileName, result, cancellationToken);
        }
        catch (XmlException ex)
        {
            Log.TrackXmlLoadFailed(logger, ex, fileName);
            return null;
        }

        if (result.Points.Count < 1)
        {
            return null;
        }

        result.Timestamp = result.Points[0].Timestamp;

        Log.AddedTrackPointsFromFile(
            logger,
            result.Points.Count,
            result.Name,
            result.Timestamp,
            fileName);

        return result;
    }

    private async Task ReadTrackAsync(
        XmlReader reader,
        string fileName,
        Track result,
        CancellationToken cancellationToken)
    {
        // Atomize the names of interest so that they can be compared by reference
        var nameTable = reader.NameTable;
        string gpx = nameTable.Add(GpxNamespace);
        string trk = nameTable.Add("trk");
        string name = nameTable.Add("name");
        string trkseg = nameTable.Add("trkseg");
        string trkpt = nameTable.Add("trkpt");
        string time = nameTable.Add("time");

        const int None = -1;

        int trackDepth = None;
        int segmentDepth = None;
        int pointDepth = None;
        int textDepth = None;

        bool hasName = false;
        bool hasTime = false;
        bool textIsName = false;

        string? text = null;
        string? longitude = null;
        string? latitude = null;
        string? timestamp = null;

        while (await reader.ReadAsync())
        {
            cancellationToken.ThrowIfCancellationRequested();

            var nodeType = reader.NodeType;

            // Any elements nested within an element being read as text are ignored
            if (nodeType is XmlNodeType.Element && textDepth is None)
            {
                if (trackDepth is None)
                {
                    if (IsElement(trk))
                    {
                        hasName = false;
                        result.Name = string.Empty;

                        if (!reader.IsEmptyElement)
                        {
                            trackDepth = reader.Depth;
                        }
                    }
                }
                else if (!hasName && IsElement(name))
                {
                    hasName = true;
                    BeginText(isName: true);
                }
                else if (pointDepth is not None)
                {
                    if (!hasTime && IsElement(time))
                    {
                        hasTime = true;
                        BeginText(isName: false);
                    }
                }
                else if (segmentDepth is None)
                {
                    if (IsElement(trkseg) && !reader.IsEmptyElement)
                    {
                        segmentDepth = reader.Depth;
                    }
                }
                else if (IsElement(trkpt))
                {
                    bool isEmpty = reader.IsEmptyElement;
                    int depth = reader.Depth;

                    longitude = reader.GetAttribute("lon");
                    latitude = reader.GetAttribute("lat");
                    timestamp = null;
                    hasTime = false;

                    if (isEmpty)
                    {
                        AddPoint();
                    }
                    else
                    {
                        pointDepth = depth;
                    }
                }
            }
            else if (nodeType is XmlNodeType.EndElement)
            {
                int depth = reader.Depth;

                if (depth == textDepth)
                {
                    EndText();
                }
                else if (depth == pointDepth)
                {
                    pointDepth = None;
                    AddPoint();
                }
                else if (depth == segmentDepth)
                {
                    segmentDepth = None;
                }
                else if (depth == trackDepth)
                {
                    trackDepth = None;
                }
            }
            else if (textDepth is not None &&
                     nodeType is XmlNodeType.Text or XmlNodeType.CDATA or XmlNodeType.SignificantWhitespace)
            {
                string value = await reader.GetValueAsync();
                text = text is null ? value : text + value;
            }
        }

        bool IsElement(string localName)
            => ReferenceEquals(reader.LocalName, localName) && ReferenceEquals(reader.NamespaceURI, gpx);

        void BeginText(bool isName)
        {
            text = null;
            textIsName = isName;

            if (reader.IsEmptyElement)
            {
                EndText();
            }
            else
            {
                textDepth = reader.Depth;
            }
        }

        void EndText()
        {
            textDepth = None;

            if (textIsName)
            {
                result.Name = text ?? string.Empty;
            }
            else
            {
                timestamp = text ?? string.Empty;
            }

            text = null;
        }

        void AddPoint()
        {
            if (!double.TryParse(longitude, NumberStyles.Number, CultureInfo.InvariantCulture, out double longitudeValue))
            {
                Log.IgnoringInvalidLongitude(logger, longitude, fileName);
                return;
            }

            if (!double.TryParse(latitude, NumberStyles.Number, CultureInfo.InvariantCulture, out double latitudeValue))
            {
                Log.IgnoringInvalidLatitude(logger, latitude, fileName);
                return;
            }

            if (!TryParseTimestamp(timestamp, out var timestampValue))
            {
                Log.IgnoringInvalidTimestamp(logger, fileName);
                return;
            }

            result.Points.Add(new()
            {
                Latitude = latitudeValue,
                Longitude = longitudeValue,
                Timestamp = timestampValue,
            });
        }
    }

    private static partial class Log
    {
        [LoggerMessage(1, LogLevel.Information, "Parsing track data from {Path}.")]
        public static partial void ParsingTrackData(ILogger logger, string path);

        [LoggerMessage(2, LogLevel.Information, "Parsed {Count} tracks from {Path}.")]
        public static partial void ParsedTrackData(ILogger logger, int count, string path);

        [LoggerMessage(3, LogLevel.Error, "Failed to load track XML from {FileName}.")]
        public static partial void TrackXmlLoadFailed(ILogger logger, Exception exception, string fileName);

        [LoggerMessage(4, LogLevel.Warning, "Ignoring longitude value {Longitude} from segment point in {FileName}.")]
        public static partial void IgnoringInvalidLongitude(ILogger logger, string? longitude, string fileName);

        [LoggerMessage(5, LogLevel.Warning, "Ignoring longitude value {Latitude} from segment point in {FileName}.")]
        public static partial void IgnoringInvalidLatitude(ILogger logger, string? latitude, string fileName);

        [LoggerMessage(6, LogLevel.Warning, "Ignoring invalid timestamp value from segment point in {FileName}.")]
        public static partial void IgnoringInvalidTimestamp(ILogger logger, string fileName);

        [LoggerMessage(7, LogLevel.Debug, "Added {Count} point(s) for track {Name} with timestamp {Timestamp:u} from {FileName}.")]
        public static partial void AddedTrackPointsFromFile(ILogger logger, int count, string name, DateTimeOffset timestamp, string fileName);
    }
}
