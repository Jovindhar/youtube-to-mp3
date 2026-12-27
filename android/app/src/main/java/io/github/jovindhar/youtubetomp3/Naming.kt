package io.github.jovindhar.youtubetomp3

/** Works out which song a video is about from what YouTube says about it. */
object Naming {
    /** Artist and title as they may be known on MusicBrainz, the most likely ones first. */
    fun guesses(video: VideoInfo): List<Pair<String, String>> {
        val parts = SongNames.split(video.title)
        return listOfNotNull(
            (video.artist to video.track).takeIf { video.artist != "" && video.track != "" },
            parts,
            parts?.let { (first, second) -> second to first }, // some write "Title - Artist"
            (SongNames.cleanChannel(video.channel) to video.title).takeIf { parts == null },
        ).distinct()
    }

    /** The names to use when MusicBrainz doesn't know the song. */
    fun fromVideo(video: VideoInfo): Song {
        if (video.artist != "" && video.track != "") return Song(video.artist, video.track)
        val (artist, title) = SongNames.split(video.title) ?: (SongNames.cleanChannel(video.channel) to video.title)
        return Song(artist, SongNames.withoutNoise(title))
    }
}
