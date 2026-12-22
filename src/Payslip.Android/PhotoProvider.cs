using Android.Content;
using Android.Database;
using Android.OS;
using AndroidUri = Android.Net.Uri;

namespace Payslip.Android;

/// <summary>Lends the camera one private file, so a photo of a payslip never lands in the gallery.</summary>
[ContentProvider(["com.ayhm1.payslip.photo"], Name = "com.ayhm1.payslip.PhotoProvider", Exported = false, GrantUriPermissions = true)]
public class PhotoProvider : ContentProvider
{
    public static readonly AndroidUri Address = AndroidUri.Parse("content://com.ayhm1.payslip.photo/photo.jpg")!;

    public static Java.IO.File FileFor(Context context) => new(context.CacheDir, "photo.jpg");

    public override ParcelFileDescriptor? OpenFile(AndroidUri uri, string mode) =>
        ParcelFileDescriptor.Open(FileFor(Context!), ParcelFileDescriptor.ParseMode(mode));

    public override bool OnCreate() => true;
    public override string? GetType(AndroidUri uri) => "image/jpeg";
    public override ICursor? Query(AndroidUri uri, string[]? projection, string? selection, string[]? args, string? order) => null;
    public override AndroidUri? Insert(AndroidUri uri, ContentValues? values) => null;
    public override int Delete(AndroidUri uri, string? selection, string[]? args) => 0;
    public override int Update(AndroidUri uri, ContentValues? values, string? selection, string[]? args) => 0;
}
