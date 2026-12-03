window.lecturePlayer = {
    seek: (video, seconds) => {
        if (video && Number.isFinite(seconds)) {
            video.currentTime = Math.max(0, seconds);
        }
    },
    attach: (video) => {
        if (!video || video.lectureSearchTimeUpdate) {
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
