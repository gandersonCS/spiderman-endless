/// <summary>
/// Entry point for the Content Builder, which builds the files in Assets/ into .xnb content
/// according to the rules in the Builder class below.
/// </summary>
/// <remarks>
/// The game project runs this automatically (see CIS580/Build/CIS580.Content.targets), passing
/// the platform and directories on the command line. Running it with no arguments uses the
/// defaults below, which is handy for debugging the builder itself.
/// Content is loaded in the game by its path relative to Assets/, without an extension:
/// Assets/Fonts/menufont.spritefont is loaded with Content.Load&lt;SpriteFont&gt;("Fonts/menufont").
/// </remarks>

using Microsoft.Xna.Framework.Content.Pipeline;
using Microsoft.Xna.Framework.Content.Pipeline.Processors;
using MonoGame.Framework.Content.Pipeline.Builder;

var defaultArgs = new ContentBuilderParams()
{
    Mode = ContentBuilderMode.Builder,
    WorkingDirectory = $"{AppContext.BaseDirectory}../../",
    SourceDirectory = "Assets",
    Platform = TargetPlatform.DesktopGL
};

var builder = new Builder();

if (args is not null && args.Length > 0)
    builder.Run(args);
else
    builder.Run(defaultArgs);

return builder.FailedToBuild > 0 ? -1 : 0;

/// <summary>
/// Defines which assets are built, and how.
/// </summary>
public class Builder : ContentBuilder
{
    public override IContentCollection GetContentCollection()
    {
        var content = new ContentCollection();

        // Each folder is built with the default importer and processor for its file type.
        // A specific asset can instead be given its own importer, processor and parameters, e.g.:
        //
        //     content.Include("Textures/sprites.png", new TextureImporter(),
        //         new TextureProcessor() { ColorKeyEnabled = false });
        //
        // and files can be copied as-is (e.g. level data) rather than built:
        //
        //     content.IncludeCopy<WildcardRule>("Levels/*.json");

        content.Include<WildcardRule>("Fonts/*.spritefont");
        content.Include<WildcardRule>("Textures/*.png");
        content.Include<WildcardRule>("Textures/Stages/*.png");     // each stage's art (see StageArt.cs)
        content.Include<WildcardRule>("Textures/Bosses/*.png");     // the bosses and their health bar (see BossArt.cs)
        content.Include<WildcardRule>("Textures/Credits/*.png");    // pictures shown during the credits (see CreditsLayer.cs)
        content.Include<WildcardRule>("Textures/Credits/*.jpg");    // (photos and comic panels too)
        content.Include<WildcardRule>("Textures/Credits/*.jpeg");
        content.Include<WildcardRule>("Textures/Menu/*.png");       // the main menu's apartment and the campaign book (see ApartmentScene.cs, CampaignLayer.cs)
        content.Include<WildcardRule>("Textures/Keys/*.png");       // key, mouse and gamepad pictures for the controls (see KeyIcons.cs)

        // the campaign book's 3D models, copied as-is: the game reads the .obj files itself (see ObjModel.cs)
        content.IncludeCopy<WildcardRule>("Models/*.obj");

        // Both sound effects and music are built as SoundEffects (.wav files import that way by
        // default), so music tracks can be cross-faded by the CIS580.Audio music player.
        content.Include<WildcardRule>("Audio/Sfx/*.wav");
        content.Include<WildcardRule>("Audio/Music/*.wav");

        // mp3 tracks the game uses. mp3s normally build as a Song, so these get forced to build as
        // SoundEffect like the wav music. I only listed the ones actually used since each one gets
        // decoded into memory and building all of them takes forever and wastes space. add a line
        // here if you need another track.
        string[] tracks =
        {
            "Intro",                                // the opening cutscene (plays once)
            "Title Loading",                        // title screen ("press any button") music
            "Title Menu",                           // main menu music
            "Title Submenu",                        // Options and pause menu music
            "Levelup",                              // jingle for a new best distance
            "Super Attack Preparation",             // a boss's last hits (the mash attack)
            "Super Attack 01",                      // a boss beaten (one of these two)
            "Super Attack 02",
            "Mechtopus KO Preparation",             // the final boss's last hits (the mash attack)
            "Mechtopus KO",                         // the final boss beaten (his ending)
            "Mothership In",                        // the credits (plays once)
            "Mothership Out",                       // after the credits, under Continue / Main Menu
        };
        foreach (var track in tracks)
            content.Include($"Audio/Music/{track}.mp3", new Mp3Importer(), new SoundEffectProcessor());

        // mp3 sound effects, built as SoundEffects the same way as the mp3 music above
        string[] mp3Sfx =
        {
            "spiderman-screaming-no",               // sometimes plays when he dies
        };
        foreach (var sfx in mp3Sfx)
            content.Include($"Audio/Sfx/{sfx}.mp3", new Mp3Importer(), new SoundEffectProcessor());

        // songs with an intro that plays once before looping (see LoopingTrack). these are 16-bit
        // wavs that get copied as-is, since the game reads the samples itself to loop seamlessly.
        // loop points are set in GameAudio.
        content.IncludeCopy<WildcardRule>("Audio/Loops/*.wav");

        return content;
    }
}
