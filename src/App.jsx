import React, { useEffect, useState, useRef } from 'react';
import { motion, AnimatePresence } from 'framer-motion';
import axios from 'axios';
import './index.css';

const App = () => {
  const [isExpanded, setIsExpanded] = useState(false);
  const [track, setTrack] = useState(null);
  
  const [currentSeconds, setCurrentSeconds] = useState(0);
  const [totalSeconds, setTotalSeconds] = useState(0);
  const [timeLabels, setTimeLabels] = useState({ current: "0:00", total: "0:00" });
  const [isPlaying, setIsPlaying] = useState(false);
  const [isDragging, setIsDragging] = useState(false);

  // Refs for high-precision, smooth progress ticking
  const isPlayingRef = useRef(false);
  const currentSecondsRef = useRef(0);
  const totalSecondsRef = useRef(0);
  const lastUpdateTimeRef = useRef(performance.now());

  const API_KEY = import.meta.env.VITE_LASTFM_API_KEY;
  const USERNAME = import.meta.env.VITE_LASTFM_USERNAME;

  const formatTime = (secs) => {
    const minutes = Math.floor(secs / 60);
    const seconds = Math.floor(secs % 60);
    return `${minutes}:${seconds < 10 ? '0' : ''}${seconds}`;
  };

  const fetchTrackDetails = async (artist, trackName) => {
    try {
      const res = await axios.get(`http://ws.audioscrobbler.com/2.0/?method=track.getInfo&api_key=${API_KEY}&artist=${encodeURIComponent(artist)}&track=${encodeURIComponent(trackName)}&format=json`);
      if (res.data.track && res.data.track.duration) {
        const ms = parseInt(res.data.track.duration);
        return Math.floor(ms / 1000); 
      }
    } catch (err) {
      return 225;
    }
    return 225;
  };

  const fetchSpotifyTrackImage = async (artist, title) => {
    try {
      const res = await axios.get(`http://ws.audioscrobbler.com/2.0/?method=track.getInfo&api_key=${API_KEY}&artist=${encodeURIComponent(artist)}&track=${encodeURIComponent(title)}&format=json`);
      if (res.data.track && res.data.track.album && res.data.track.album.image) {
        return res.data.track.album.image;
      }
    } catch (err) {
      console.error("Failed to fetch image from Last.fm:", err);
    }
    return null;
  };

  // Set ignore mouse events on mount
  useEffect(() => {
    if (window.electronAPI) {
      window.electronAPI.setIgnoreMouseEvents(true, { forward: true });
    }
  }, []);

  // Poll Spotify status
  useEffect(() => {
    const checkStatus = async () => {
      let isNativeSuccess = false;

      if (window.electronAPI) {
        try {
          const status = await window.electronAPI.getSpotifyStatus();
          
          if (status && status.status === "success" && status.spotifyActive) {
            const apiPlaying = status.playing;
            const apiPosition = status.position;
            const apiDuration = status.duration;

            setIsPlaying(apiPlaying);
            isPlayingRef.current = apiPlaying;
            
            setTotalSeconds(apiDuration);
            totalSecondsRef.current = apiDuration;

            // Check if track name or artist changed
            const isNewTrack = !track || track.name !== status.title || track.artist?.['#text'] !== status.artist;

            if (!isDragging) {
              const now = performance.now();
              const currentEst = currentSecondsRef.current;
              const diff = Math.abs(apiPosition - currentEst);
              
              if (isNewTrack || diff > 1.5 || apiPosition === 0 || !apiPlaying) {
                // Hard sync to API position
                setCurrentSeconds(apiPosition);
                currentSecondsRef.current = apiPosition;
                lastUpdateTimeRef.current = now;
                setTimeLabels({
                  current: formatTime(apiPosition),
                  total: formatTime(apiDuration)
                });
              } else {
                // Smooth adjustment: only advance position if the api position is ahead of us.
                // This prevents backward jumps (stuttering).
                if (apiPosition > currentEst) {
                  setCurrentSeconds(apiPosition);
                  currentSecondsRef.current = apiPosition;
                  lastUpdateTimeRef.current = now;
                }
              }
            }
            
            if (isNewTrack) {
              const newTrackObj = {
                name: status.title,
                artist: { '#text': status.artist },
                image: null
              };
              setTrack(newTrackObj);

              // Fetch album art asynchronously
              const images = await fetchSpotifyTrackImage(status.artist, status.title);
              if (images) {
                setTrack(t => t && t.name === status.title ? { ...t, image: images } : t);
              }
            }
            
            isNativeSuccess = true;
          }
        } catch (err) {
          console.error("Error fetching Spotify SMTC status:", err);
        }
      }

      // Fallback: Last.fm polling if Spotify is not active/playing or we are in a web browser
      if (!isNativeSuccess) {
        try {
          const res = await axios.get(`http://ws.audioscrobbler.com/2.0/?method=user.getrecenttracks&user=${USERNAME}&api_key=${API_KEY}&format=json&limit=1&_ts=${Date.now()}`);
          const latest = res.data.recenttracks.track[0];
          const isPlayingNow = latest['@attr']?.nowplaying === 'true';
          
          setIsPlaying(isPlayingNow);
          isPlayingRef.current = isPlayingNow;

          if (latest?.name !== track?.name) {
            setTrack(latest);
            const totalSecs = await fetchTrackDetails(latest.artist['#text'], latest.name);
            setTotalSeconds(totalSecs);
            totalSecondsRef.current = totalSecs;
            if (!isDragging) {
              setCurrentSeconds(0);
              currentSecondsRef.current = 0;
              lastUpdateTimeRef.current = performance.now();
              setTimeLabels({ current: "0:00", total: formatTime(totalSecs) });
            }
          }
        } catch (err) {
          console.error("Gagal sinkronisasi data Last.fm");
        }
      }
    };

    checkStatus();
    const interval = setInterval(checkStatus, 1000); // Poll every second for precision
    return () => clearInterval(interval);
  }, [track, isDragging]);

  // Local ticker to increment time smoothly between polls (runs at 100ms)
  useEffect(() => {
    const tickInterval = 100;
    const timer = setInterval(() => {
      if (isPlayingRef.current && !isDragging) {
        const now = performance.now();
        const elapsed = (now - lastUpdateTimeRef.current) / 1000;
        lastUpdateTimeRef.current = now;

        let nextSecs = currentSecondsRef.current + elapsed;
        if (nextSecs >= totalSecondsRef.current && totalSecondsRef.current > 0) {
          nextSecs = totalSecondsRef.current;
        }

        currentSecondsRef.current = nextSecs;
        setCurrentSeconds(nextSecs);
        
        setTimeLabels(t => ({
          ...t,
          current: formatTime(Math.floor(nextSecs)),
          total: formatTime(totalSecondsRef.current)
        }));
      } else {
        lastUpdateTimeRef.current = performance.now();
      }
    }, tickInterval);

    return () => clearInterval(timer);
  }, [isDragging]);

  const getImg = (size) => {
    const url = track?.image?.[size]?.['#text'];
    if (url && url !== "") return url;
    // Premium SVG offline placeholder
    return `data:image/svg+xml;utf8,<svg xmlns="http://www.w3.org/2000/svg" width="300" height="300" viewBox="0 0 300 300"><rect width="300" height="300" fill="%23121212"/><circle cx="150" cy="150" r="80" fill="%23282828"/><path d="M150 110v80M120 130l30-20 30 20" stroke="%23b3b3b3" stroke-width="8" stroke-linecap="round" stroke-linejoin="round" fill="none"/></svg>`;
  };

  const progressPercent = totalSeconds > 0 ? (currentSeconds / totalSeconds) * 100 : 0;

  return (
    <div className="main-wrapper">
      {!window.electronAPI && (
        <div className="browser-warning">
          ⚠️ Running in web browser. Please use the floating desktop widget to control Spotify.
        </div>
      )}
      <motion.div
        layout
        onClick={() => setIsExpanded(!isExpanded)}
        onMouseEnter={() => {
          if (window.electronAPI) window.electronAPI.setIgnoreMouseEvents(false);
        }}
        onMouseLeave={() => {
          if (window.electronAPI) window.electronAPI.setIgnoreMouseEvents(true, { forward: true });
        }}
        transition={{ type: 'spring', stiffness: 400, damping: 30 }}
        className={`island-container ${isExpanded ? 'state-expanded' : 'state-collapsed'}`}
      >
        <AnimatePresence mode="wait">
          {!isExpanded ? (
            <motion.div 
              key="pill" 
              initial={{ opacity: 0 }} 
              animate={{ opacity: 1 }} 
              exit={{ opacity: 0 }} 
              className="pill-content"
            >
              <img src={getImg(1)} className="img-mini" alt="album" />
              <div className="mini-viz">
                <div className={`bar bar-1 ${!isPlaying ? 'paused' : ''}`}></div>
                <div className={`bar bar-2 ${!isPlaying ? 'paused' : ''}`}></div>
                <div className={`bar bar-3 ${!isPlaying ? 'paused' : ''}`}></div>
                <div className={`bar bar-4 ${!isPlaying ? 'paused' : ''}`}></div>
              </div>
            </motion.div>
          ) : (
            <motion.div 
              key="tag" 
              initial={{ opacity: 0, scale: 0.95 }} 
              animate={{ opacity: 1, scale: 1 }} 
              exit={{ opacity: 0 }} 
              className="tag-content"
            >
              <img src={getImg(3)} className="img-large" alt="album" />
              <div className="track-details">
                <div className="meta">
                  <h1 className="song-title">{track?.name || "Music"}</h1>
                  <p className="artist-name">{track?.artist?.['#text'] || "Unknown Artist"}</p>
                </div>
                <div className="progress-area" onClick={(e) => e.stopPropagation()}>
                  <input
                    type="range"
                    min={0}
                    max={totalSeconds || 1}
                    value={currentSeconds}
                    className="timeline-slider"
                    style={{ backgroundSize: `${progressPercent}% 100%` }}
                    onChange={(e) => {
                      setIsDragging(true);
                      const val = parseFloat(e.target.value);
                      setCurrentSeconds(val);
                      currentSecondsRef.current = val;
                      setTimeLabels(t => ({ ...t, current: formatTime(val) }));
                    }}
                    onMouseUp={(e) => {
                      const val = parseFloat(e.target.value);
                      if (window.electronAPI) {
                        window.electronAPI.spotifySeek(val);
                      }
                      currentSecondsRef.current = val;
                      lastUpdateTimeRef.current = performance.now();
                      setIsDragging(false);
                    }}
                    onTouchEnd={(e) => {
                      const val = parseFloat(e.target.value);
                      if (window.electronAPI) {
                        window.electronAPI.spotifySeek(val);
                      }
                      currentSecondsRef.current = val;
                      lastUpdateTimeRef.current = performance.now();
                      setIsDragging(false);
                    }}
                  />
                  <div className="times">
                    <span>{timeLabels.current}</span>
                    <span>{timeLabels.total}</span>
                  </div>
                </div>
                <div className="playback-controls">
                  <button className="control-btn" onClick={(e) => { e.stopPropagation(); if (window.electronAPI) window.electronAPI.spotifyPrevious(); }}>
                    <svg width="16" height="16" viewBox="0 0 24 24" fill="currentColor">
                      <path d="M6 6h2v12H6zm3.5 6l8.5 6V6z"/>
                    </svg>
                  </button>
                  <button className="control-btn play-pause" onClick={(e) => { 
                    e.stopPropagation(); 
                    const nextPlaying = !isPlaying;
                    setIsPlaying(nextPlaying);
                    isPlayingRef.current = nextPlaying;
                    if (window.electronAPI) window.electronAPI.spotifyPlayPause(); 
                  }}>
                    {isPlaying ? (
                      <svg width="20" height="20" viewBox="0 0 24 24" fill="currentColor">
                        <path d="M6 19h4V5H6v14zm8-14v14h4V5h-4z"/>
                      </svg>
                    ) : (
                      <svg width="20" height="20" viewBox="0 0 24 24" fill="currentColor">
                        <path d="M8 5v14l11-7z"/>
                      </svg>
                    )}
                  </button>
                  <button className="control-btn" onClick={(e) => { e.stopPropagation(); if (window.electronAPI) window.electronAPI.spotifyNext(); }}>
                    <svg width="16" height="16" viewBox="0 0 24 24" fill="currentColor">
                      <path d="M6 18l8.5-6L6 6v12zM16 6v12h2V6h-2z"/>
                    </svg>
                  </button>
                </div>
              </div>
            </motion.div>
          )}
        </AnimatePresence>
      </motion.div>
    </div>
  );
};

export default App;