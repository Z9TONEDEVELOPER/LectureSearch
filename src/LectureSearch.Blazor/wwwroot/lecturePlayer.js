const vimeoPlayers = new WeakMap();
let vimeoSdkPromise;

const loadVimeoPlayerSdk = () => {
    if (window.Vimeo?.Player) {
        return Promise.resolve(window.Vimeo.Player);
    }

    if (vimeoSdkPromise) {
        return vimeoSdkPromise;
    }

    vimeoSdkPromise = new Promise((resolve, reject) => {
        const script = document.createElement("script");
        script.src = "https://player.vimeo.com/api/player.js";
        script.onload = () => window.Vimeo?.Player
            ? resolve(window.Vimeo.Player)
            : reject(new Error("Vimeo Player SDK did not initialize."));
        script.onerror = () => reject(new Error("Could not load the Vimeo Player SDK."));
        document.head.appendChild(script);
    });

    return vimeoSdkPromise;
};

window.lecturePlayer = {
    seek: (video, seconds) => {
        if (video && Number.isFinite(seconds)) {
            video.currentTime = Math.max(0, seconds);
        }
    },
    seekEmbedded: async (frame, seconds) => {
        if (!(frame instanceof HTMLIFrameElement) || !Number.isFinite(seconds)) {
            return;
        }

        const url = new URL(frame.src);
        const time = Math.max(0, seconds);
        if (url.hostname === "www.youtube-nocookie.com") {
            frame.contentWindow?.postMessage(JSON.stringify({
                event: "command",
                func: "seekTo",
                args: [time, true]
            }), url.origin);
            return;
        }

        if (url.hostname === "player.vimeo.com") {
            try {
                const Player = await loadVimeoPlayerSdk();
                let player = vimeoPlayers.get(frame);
                if (!player) {
                    player = new Player(frame);
                    vimeoPlayers.set(frame, player);
                }
                await player.setCurrentTime(time);
            } catch (error) {
                console.warn("Could not seek Vimeo player.", error);
            }
            return;
        }

        if (url.hostname === "www.dailymotion.com") {
            url.searchParams.set("start", Math.floor(time).toString());
        } else if (url.hostname === "rutube.ru") {
            url.searchParams.set("t", Math.floor(time).toString());
        } else {
            return;
        }

        frame.src = url.toString();
    },
    attach: (video) => {
        if (!(video instanceof HTMLVideoElement) || video.lectureSearchTimeUpdate) {
            return;
        }

        const segments = video.closest(".lecture-details")
            ?.querySelectorAll(".transcript-segment") ?? [];
        let activeSegment = null;
        const updateActiveSegment = () => {
            const currentTime = video.currentTime;
            let low = 0;
            let high = segments.length - 1;

            while (low <= high) {
                const middle = Math.floor((low + high) / 2);
                const segment = segments[middle];
                const start = Number(segment.dataset.startSeconds);
                const end = Number(segment.dataset.endSeconds);

                if (currentTime < start) {
                    high = middle - 1;
                } else if (currentTime > end) {
                    low = middle + 1;
                } else {
                    if (activeSegment !== segment) {
                        activeSegment?.classList.remove("active-transcript-segment");
                        activeSegment?.removeAttribute("aria-current");
                        segment.classList.add("active-transcript-segment");
                        segment.setAttribute("aria-current", "true");
                        activeSegment = segment;
                    }
                    return;
                }
            }

            activeSegment?.classList.remove("active-transcript-segment");
            activeSegment?.removeAttribute("aria-current");
            activeSegment = null;
        };

        video.lectureSearchTimeUpdate = updateActiveSegment;
        video.addEventListener("timeupdate", updateActiveSegment);
        video.addEventListener("seeked", updateActiveSegment);
        updateActiveSegment();
    },
    detach: (video) => {
        if (!video?.lectureSearchTimeUpdate) {
            return;
        }

        video.removeEventListener("timeupdate", video.lectureSearchTimeUpdate);
        video.removeEventListener("seeked", video.lectureSearchTimeUpdate);
        delete video.lectureSearchTimeUpdate;
    }
};
