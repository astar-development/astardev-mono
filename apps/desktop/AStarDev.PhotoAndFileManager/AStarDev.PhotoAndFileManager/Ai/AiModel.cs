namespace AStarDev.PhotoAndFileManager.Ai;

/// <summary>One file an AI feature needs, such as a model or its tokenizer's vocabulary, downloaded once from its official source and checked against <see cref="Sha256"/>.</summary>
/// <param name="Name">What it is, as shown to the user.</param>
/// <param name="Version">The upstream version; part of the folder it is kept in, so a new version is downloaded beside the old one.</param>
/// <param name="FileName">The file name it is kept under.</param>
/// <param name="Source">Where it is downloaded from, pinned to one upstream revision.</param>
/// <param name="Sha256">The SHA-256 of the file, in lower-case hex.</param>
/// <param name="Size">The size in bytes.</param>
/// <param name="Licence">The licence it is published under.</param>
internal sealed record AiModel(string Name, string Version, string FileName, Uri Source, string Sha256, long Size, string Licence);

/// <summary>Every file the photo and file manager's AI features use. Photos never leave the machine: these files only come down.</summary>
internal static class AiModels
{
    private const string ClipRevision = "6b7c523703ae26e39be4b03774966f8571c7f523";
    private const string OpenCvZooRevision = "48b10fa505aeb51fbd127fc60a5c660040e823b7";

    /// <summary>CLIP ViT-B/32's image encoder, 8-bit quantised, which turns a photo into an embedding.</summary>
    public static readonly AiModel ClipImage = Clip("CLIP ViT-B/32 image encoder", "onnx/vision_model_quantized.onnx", "583fd1110a514667812fee7d684952aaf82a99b959760c8d7dca7e0ab9839299", 89_117_001);

    /// <summary>CLIP ViT-B/32's text encoder, 8-bit quantised, which turns a label into an embedding comparable with a photo's.</summary>
    public static readonly AiModel ClipText = Clip("CLIP ViT-B/32 text encoder", "onnx/text_model_quantized.onnx", "73baab855d406190da9faa498cfedf65f15cf309f4cc7385b7b032e6d08e5c3a", 64_504_507);

    /// <summary>The CLIP tokenizer's vocabulary.</summary>
    public static readonly AiModel ClipVocabulary = Clip("CLIP tokenizer vocabulary", "vocab.json", "5047b556ce86ccaf6aa22b3ffccfc52d391ea4accdab9c2f2407da5b742d4363", 862_328);

    /// <summary>The CLIP tokenizer's merge rules.</summary>
    public static readonly AiModel ClipMerges = Clip("CLIP tokenizer merges", "merges.txt", "9fd691f7c8039210e0fced15865466c65820d09b63988b0174bfe25de299051a", 524_619);

    /// <summary>YuNet, which finds faces and their five landmarks in a photo.</summary>
    public static readonly AiModel FaceDetector = new(
        "YuNet face detector", "2023mar", "face_detection_yunet_2023mar.onnx",
        new Uri($"https://github.com/opencv/opencv_zoo/raw/{OpenCvZooRevision}/models/face_detection_yunet/face_detection_yunet_2023mar.onnx"),
        "8f2383e4dd3cfbb4553ea8718107fc0423210dc964f9f4280604804ed2552fa4", 232_589, "MIT");

    /// <summary>SFace, which turns a face into an embedding, so faces of the same person are close.</summary>
    public static readonly AiModel FaceRecogniser = new(
        "SFace face recogniser", "2021dec", "face_recognition_sface_2021dec.onnx",
        new Uri($"https://github.com/opencv/opencv_zoo/raw/{OpenCvZooRevision}/models/face_recognition_sface/face_recognition_sface_2021dec.onnx"),
        "0ba9fbfa01b5270c96627c4ef784da859931e02f04419c829e83484087c34e79", 38_696_353, "Apache-2.0");

    /// <summary>Every file, in the order the settings page lists them.</summary>
    public static readonly IReadOnlyList<AiModel> All = [ClipImage, ClipText, ClipVocabulary, ClipMerges, FaceDetector, FaceRecogniser];

    private static AiModel Clip(string name, string path, string sha256, long size)
        => new(name, "clip-vit-base-patch32", Path.GetFileName(path), new Uri($"https://huggingface.co/Xenova/clip-vit-base-patch32/resolve/{ClipRevision}/{path}"), sha256, size, "MIT");
}
