// Copyright (c) Martin Costello, 2021. All rights reserved.
// Licensed under the Apache 2.0 license. See the LICENSE file in the project root for full license information.

import moment from 'moment';
import { Track } from '../models/Track';
import { TrackMap } from './TrackMap';

function createInfoWindowMetadata(label: string, value: string, documentObject: Pick<Document, 'createElement'>): HTMLParagraphElement {
    const paragraph = documentObject.createElement('p');
    paragraph.className = 'card-text';
    paragraph.textContent = `${label}: `;

    const span = documentObject.createElement('span');
    span.textContent = value;

    paragraph.appendChild(span);

    return paragraph;
}

export function createInfoWindowContent(
    trackName: string,
    displayDuration: string,
    displayDistance: string,
    documentObject: Pick<Document, 'createElement'>
): HTMLDivElement {
    const content = documentObject.createElement('div');
    content.className = 'card border-secondary mb-3';

    const header = documentObject.createElement('div');
    header.className = 'card-header';
    header.textContent = trackName;

    const body = documentObject.createElement('div');
    body.className = 'card-body text-secondary';
    body.appendChild(createInfoWindowMetadata('Duration', displayDuration, documentObject));
    body.appendChild(createInfoWindowMetadata('Distance', displayDistance, documentObject));

    content.appendChild(header);
    content.appendChild(body);

    return content;
}

export class TrackPath {
    private static blue: string = '#0000FF';
    private static red: string = '#FF0000';

    private readonly button: Element;
    private readonly container: Element;
    private readonly map: TrackMap;
    private readonly panel: Element;
    private readonly route: google.maps.Polyline;
    private readonly name: string;

    private readonly distanceInMeters: number;
    private readonly displayDistance: string;
    private readonly displayDuration: string;

    private expanded: boolean = false;
    private highlighted: boolean = false;
    private visible: boolean;
    private bounds: google.maps.LatLngBounds | null = null;

    constructor(container: Element, track: Track, map: TrackMap, useMiles: boolean) {
        this.map = map;
        this.name = track.name;
        this.route = this.createRoute(track);
        this.distanceInMeters = google.maps.geometry.spherical.computeLength(this.route.getPath());
        this.visible = true;

        this.container = container;
        this.panel = this.container.querySelector('.track-item-panel')!;

        this.button = this.panel.querySelector('[data-js-visible]')!;
        this.button.addEventListener('click', () => {
            if (this.visible) {
                this.hidePath();
            } else {
                this.showPath();
            }
        });

        const startMoment = moment(track.timestamp);

        const titleElement = this.container.querySelector('.track-item-title')!;
        titleElement.setAttribute('title', startMoment.fromNow());

        const startElement = this.panel.querySelector('[data-js-start]')!;
        startElement.textContent = startMoment.format('lll');
        startElement.setAttribute('title', startMoment.toISOString());

        const endMoment = moment(track.points[track.points.length - 1].timestamp);

        const endElement = this.panel.querySelector('[data-js-end]')!;
        endElement.textContent = endMoment.format('lll');
        endElement.setAttribute('title', endMoment.toISOString());

        const duration = moment.duration(endMoment.diff(startMoment));

        this.displayDuration = duration.humanize();

        const durationElement = this.panel.querySelector('[data-js-duration]')!;
        durationElement.textContent = this.displayDuration;
        durationElement.setAttribute('title', duration.toISOString());

        const distanceInMeters = this.getDistanceInMeters();
        const distance = this.getDistanceInPreferredUnits(useMiles);
        const units = useMiles ? 'miles' : 'km';

        const numberToText = (value: number, units: string) => {
            const options = { maximumFractionDigits: 2, minimumFractionDigits: 2 };
            return `${value.toLocaleString(undefined, options)} ${units}`;
        };

        this.displayDistance = numberToText(distance, units);

        const distanceElement = this.panel.querySelector('[data-js-distance]')!;
        distanceElement.textContent = this.displayDistance;
        distanceElement.setAttribute('title', numberToText(distanceInMeters, 'meters'));

        const pace = duration.asMinutes() / distance;
        const paceUnit = useMiles ? 'mile' : 'km';

        const paceMinutes = Math.floor(pace);
        const paceSeconds = ((pace % 1) * 60).toFixed(0);

        const paceElement = this.panel.querySelector('[data-js-pace]')!;
        paceElement.textContent = `${paceMinutes}'${paceSeconds}"/${paceUnit}`;

        this.container.addEventListener('click', () => {
            this.expanded = !this.expanded;
        });
        this.container.addEventListener('mouseover', () => {
            this.highlightIfNotAlready();
        });
        this.container.addEventListener('mouseout', () => {
            this.highlightIfNotAlready();
        });
    }

    getBounds(): google.maps.LatLngBounds {
        if (this.bounds === null) {
            const bounds = new google.maps.LatLngBounds();
            this.getPoints().forEach((point) => {
                bounds.extend(point);
            });
            this.bounds = bounds;
        }
        return this.bounds;
    }

    getDistanceInMeters(): number {
        return this.distanceInMeters;
    }

    getDistanceInPreferredUnits(useMiles: boolean): number {
        const distanceInMeters = this.getDistanceInMeters();
        if (useMiles) {
            return distanceInMeters * 0.000621371;
        } else {
            return distanceInMeters / 1000.0;
        }
    }

    getPoints(): readonly google.maps.LatLng[] {
        return this.route.getPath().getArray();
    }

    hidePath() {
        this.visible = false;
        this.route.setMap(null);
        this.button.textContent = 'Show';
    }

    removeFromMap() {
        this.route.setMap(null);
    }

    showPath() {
        this.visible = true;
        this.route.setMap(this.map.getMap());
        this.button.textContent = 'Hide';
    }

    toggleHighlighting() {
        this.highlighted = !this.highlighted;
        this.route.setOptions({
            strokeColor: this.highlighted ? TrackPath.blue : TrackPath.red,
            zIndex: this.highlighted ? 1 : 0,
        });
    }

    private createRoute(track: Track): google.maps.Polyline {
        const route = new google.maps.Polyline({
            geodesic: true,
            icons: ['10%', '20%', '30%', '40%', '50%', '60%', '70%', '80%', '90%'].map((percent) => ({
                icon: { path: google.maps.SymbolPath.FORWARD_CLOSED_ARROW },
                offset: percent,
            })),
            path: track.points.map((point) => new google.maps.LatLng(point.latitude, point.longitude)),
            strokeColor: TrackPath.red,
            strokeOpacity: 1.0,
            strokeWeight: 1,
            zIndex: 0,
        });

        const googleMap = this.map.getMap();
        const infoWindow = new google.maps.InfoWindow();

        google.maps.event.addListener(route, 'mouseout', () => {
            this.highlightIfNotAlready();
            infoWindow.close();
        });
        google.maps.event.addListener(route, 'mouseover', (e: any) => {
            this.highlightIfNotAlready();

            const infoWindowContent = createInfoWindowContent(this.name, this.displayDuration, this.displayDistance, document);

            infoWindow.setContent(infoWindowContent);
            infoWindow.setPosition(e.latLng);
            infoWindow.open(googleMap);
        });

        route.setMap(googleMap);

        return route;
    }

    private highlightIfNotAlready() {
        if (!this.expanded) {
            this.toggleHighlighting();
        }
    }
}
