public enum KnockbackDirectionMode
{
    Front,                  // Pure Horizontal Forward
    Right,                  // Pure Side Right
    Left,                   // Pure Side Left
    Up,                     // Pure Vertical Launcher
    Down,                   // Pure Vertical Spike
    OutwardFromHitPoint,    // Radial Impulse
    // --- NEW HYBRID TRAJECTORIES ---
    UpForward,              // 45° Diagonal Pop-up (Ideal for Aerial Combo Starters)
    UpBackward,             // 45° Overhead Launch
    DownForward,            // Angled Ground-Slam / Tech-Chase Setup
    DownBackward            // Reverse Spiked Rebound
}