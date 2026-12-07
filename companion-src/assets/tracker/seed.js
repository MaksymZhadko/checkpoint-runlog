const SEEDS = (() => {
  const metroGuide = "https://steamcommunity.com/sharedfiles/filedetails/?id=2559673748";
  const hollowGuide = "https://steamcommunity.com/sharedfiles/filedetails/?id=936948247";
  const celesteGuide = "https://gemelog.jp/en/games/celeste/";
  const achievement = (id, title, description, chapter, icon, steps, source) =>
    ({ id, title, description, chapter, icon, steps, source });

  return [
    {
      id: "metro", name: "Metro Exodus", genre: "Survival FPS", platform: "PC", art: "assets/metro.jpg",
      routeLabel: "Main campaign", listing: "https://steamcommunity.com/achievements/412020",
      chapters: ["Moscow", "Winter", "The Volga", "Spring", "Yamantau", "The Caspian", "Summer", "The Taiga", "Autumn", "The Dead City"],
      achievements: [
        achievement("exodus", "Exodus", "Escape Moscow aboard the train.", "Moscow", "train", [
          "Follow Anna and the crew to the railway depot.",
          "Finish the train sequence and continue until the Winter chapter begins."
        ], metroGuide),
        achievement("aurora", "Aurora", "Give the crew’s locomotive its name.", "Winter", "star", [
          "Join the crew by the radio during the first train interlude.",
          "Tune in to the story broadcast and stay for the conversation about the train’s name."
        ], metroGuide),
        achievement("regatta", "Regatta", "Board a rowboat on the Volga.", "The Volga", "waves", [
          "Follow Anna toward the flooded church at the beginning of the Volga chapter.",
          "Interact with the rowboat at the water’s edge to board it."
        ], metroGuide),
        achievement("brakeman", "Brakeman", "Uncouple both cars on the pursuing train.", "Moscow", "link", [
          "When you board the other train near the end of Moscow, check each passage between cars.",
          "Use both red coupling levers as you move forward. Finish this before leaving the train."
        ], metroGuide),
        achievement("on-air", "Join us on air", "Find music on the Aurora’s radio.", "Winter", "radio", [
          "Use the train radio during a quiet interlude when you can tune it freely.",
          "Sweep slowly through the frequencies. Stop on a station playing music and listen."
        ], metroGuide),
        achievement("railwayman", "Railwayman", "Take the controls of the Volga trolley.", "The Volga", "train", [
          "During the railcar assignment, follow the objective through the terminal.",
          "At the depot, climb aboard the trolley and interact with the controls."
        ], metroGuide),
        achievement("crew-friend", "Friend of the Crew", "Recover the guitar and Nastya’s teddy bear.", "The Volga", "music", [
          "Speak to Nastya and listen to the crew near the Aurora to mark the two requests.",
          "Climb the bandit camp tower for the guitar. Look beside the railing at the top.",
          "Follow the teddy bear marker and pick up the toy at the demon’s nest before leaving the Volga."
        ], metroGuide),
        achievement("hardcore", "Hardcore", "Finish a campaign on Ranger Hardcore.", "Full campaign", "shield", [
          "Start a fresh campaign with Ranger Hardcore selected and keep the difficulty for the run.",
          "Progress through the story to the ending. Use the game’s checkpoints to resume between sessions."
        ], metroGuide)
      ],
      challenges: [
        { id: "ranger", title: "Ranger Hardcore", rules: "Finish the main campaign on Ranger Hardcore. Use the game’s normal checkpoints and keep the same difficulty throughout.", level: "Hard", status: "Ready" },
        { id: "volga", title: "Volga keepsakes", rules: "Collect the guitar and teddy bear before leaving the Volga. Finish the chapter with both requests fulfilled.", level: "Normal", status: "Ready" }
      ]
    },
    {
      id: "hollow", name: "Hollow Knight", genre: "Metroidvania", platform: "PC", art: "assets/hollow-knight.jpg",
      routeLabel: "Standard ending route", listing: "https://steamcommunity.com/achievements/367520",
      chapters: ["Forgotten Crossroads", "Greenpath", "Fungal Wastes", "City of Tears", "Crystal Peak", "Resting Grounds", "Royal Waterways", "Ancient Basin", "The Three Dreamers", "Temple of the Black Egg"],
      achievements: [
        achievement("falsehood", "Falsehood", "Overcome the False Knight.", "Forgotten Crossroads", "shield", [
          "Descend the well in Dirtmouth and explore the center of the Forgotten Crossroads.",
          "Enter the large arena and complete the entire encounter. Leaving through the breakable wall skips the unlock."
        ], hollowGuide),
        achievement("charmed", "Charmed", "Find or buy your first charm.", "Forgotten Crossroads", "star", [
          "Visit Cornifer in the Crossroads and buy his area map.",
          "Return to Iselda’s shop in Dirtmouth and buy Wayward Compass. Finding any other charm first also counts."
        ], hollowGuide),
        achievement("resolve", "Test of Resolve", "Win the first encounter with Hornet.", "Greenpath", "flag", [
          "Learn Vengeful Spirit in the Ancestral Mound, then open the route west into Greenpath.",
          "Follow Hornet through Greenpath to her arena. Win the encounter, then pick up the Mothwing Cloak."
        ], hollowGuide),
        achievement("respect", "Respect", "Defeat the three Mantis Lords.", "Fungal Wastes", "crown", [
          "Find the Mantis Claw in Mantis Village and open the passage beneath the village.",
          "Approach the thrones and accept the challenge. Complete both phases of the fight."
        ], hollowGuide)
      ],
      challenges: [
        { id: "hornet", title: "One-life Greenpath", rules: "Begin a fresh save and defeat Hornet in Greenpath without dying. Restart the attempt after any death.", level: "Hard", status: "Ready" }
      ]
    },
    {
      id: "celeste", name: "Celeste", genre: "Precision platformer", platform: "PC", art: "assets/celeste.jpg",
      routeLabel: "Main climb", listing: "https://steamcommunity.com/achievements/504230",
      chapters: ["Prologue", "Forsaken City", "Old Site", "Celestial Resort", "Golden Ridge", "Mirror Temple", "Reflection", "The Summit"],
      achievements: [
        achievement("forsaken", "Forsaken", "Clear the main route through Chapter 1.", "Forsaken City", "mountain", [
          "Ride the moving platforms and use green crystals to recharge your air dash.",
          "Follow the route to the chapter-complete screen. You can return for strawberries later."
        ], celesteGuide),
        achievement("archaeology", "Archaeology", "Finish Chapter 2’s Old Site.", "Old Site", "moon", [
          "Find the mirror to wake the starry dream blocks. Dash into a block toward a clear exit.",
          "Keep moving through the chase and follow the main path to the chapter’s end."
        ], celesteGuide),
        achievement("checking-out", "Checking Out", "Make it through Chapter 3’s hotel.", "Celestial Resort", "key", [
          "In the Huge Mess section, speak with Oshiro and work through the three clutter branches.",
          "Follow the open route to the roof and survive the chase to finish the chapter."
        ], celesteGuide),
        achievement("breathe", "Breathe", "Reach the end of Chapter 4.", "Golden Ridge", "wind", [
          "Use the wind direction to plan each jump. Aim your bubble before it launches.",
          "Ride the moving blocks and clouds along the main route to the chapter exit."
        ], celesteGuide)
      ],
      challenges: [
        { id: "city", title: "Clean city climb", rules: "Clear Forsaken City A-Side from its beginning with zero deaths in that attempt. Optional berries can wait.", level: "Hard", status: "Ready" }
      ]
    }
  ];
})();
