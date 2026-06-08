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
  
  const timerRef = useRef(null);

  const API_KEY = import.meta.env.VITE_LASTFM_API_KEY;
  const USERNAME = import.meta.env.VITE_LASTFM_USERNAME;

  const formatTime = (secs) => {
    const minutes = Math.floor(secs / 60);
    const seconds = secs % 60;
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

  useEffect(() => {
    const fetchTrack = async () => {
      try {
        const res = await axios.get(`http://ws.audioscrobbler.com/2.0/?method=user.getrecenttracks&user=${USERNAME}&api_key=${API_KEY}&format=json&limit=1&_ts=${Date.now()}`);
        const latest = res.data.recenttracks.track[0];
        
        // Cek apakah lagu benar-benar sedang diputar (Real-time)
        const isPlayingNow = latest['@attr']?.nowplaying === 'true';
        setIsPlaying(isPlayingNow);

        if (latest?.name !== track?.name) {
          setTrack(latest);
          const totalSecs = await fetchTrackDetails(latest.artist['#text'], latest.name);
          setTotalSeconds(totalSecs);
          setCurrentSeconds(0);
          setTimeLabels({ current: "0:00", total: formatTime(totalSecs) });
        }

        if (window.electronAPI) {
          if (isPlayingNow) {
            window.electronAPI.showWindow();
          } else {
            window.electronAPI.hideWindow(); 
          }
        }

      } catch (err) {
        console.error("Gagal sinkronisasi data Last.fm");
      }
    };

    fetchTrack();
    const interval = setInterval(fetchTrack, 5000);
    return () => clearInterval(interval);
  }, [track]);

  useEffect(() => {
    if (track && isPlaying) {
      if (timerRef.current) clearInterval(timerRef.current);
      
      timerRef.current = setInterval(() => {
        setCurrentSeconds((prev) => {
          if (prev >= totalSeconds && totalSeconds > 0) {
            return totalSeconds; 
          }
          const nextSecs = prev + 1;
          setTimeLabels(t => ({ ...t, current: formatTime(nextSecs) }));
          return nextSecs;
        });
      }, 1000);
    } else {
      if (timerRef.current) {
        clearInterval(timerRef.current);
        timerRef.current = null;
      }
    }

    return () => {
      if (timerRef.current) clearInterval(timerRef.current);
    };
  }, [track, totalSeconds, isPlaying]);

  const getImg = (size) => {
    const url = track?.image?.[size]?.['#text'];
    return url && url !== "" ? url : 'https://via.placeholder.com/300/121212/FFFFFF?text=No+Cover';
  };

  const progressPercent = totalSeconds > 0 ? (currentSeconds / totalSeconds) * 100 : 0;

  return (
    <div className="main-wrapper">
      <motion.div
        layout
        onClick={() => setIsExpanded(!isExpanded)}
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
                <div className="progress-area">
                  <div className="bar-bg">
                    <motion.div 
                      className="bar-fill" 
                      animate={{ width: `${progressPercent}%` }} 
                      transition={{ ease: "linear", duration: 0.2 }} 
                    />
                  </div>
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
                  <button className="control-btn play-pause" onClick={(e) => { e.stopPropagation(); if (window.electronAPI) window.electronAPI.spotifyPlayPause(); }}>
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