using AgroFleet.Application;
using AgroFleet.Domain;
using AgroFleet.Maui.Services;
using AgroFleet.Maui.ViewModels;

namespace AgroFleet.Maui.Views;

public sealed class AttachmentPage(Workspace vm,Guid machine,Guid? work,Guid? repair,bool allowAdd,bool allowRemove) : ContentPage
{
    protected override async void OnAppearing()
    {
        base.OnAppearing();
        await Refresh();
    }

    private async Task Refresh()
    {
        await vm.Refresh();
        Title="Документы и фото";
        var body=new VerticalStackLayout { Padding=20,Spacing=10 };
        body.Children.Add(new Label { Text=Title,FontSize=25,FontAttributes=FontAttributes.Bold });
        if (allowAdd)
        {
            body.Children.Add(MachinePassportPage.Action("Выбрать PDF или фото",async ()=>
                await Attach(await FilePicker.Default.PickAsync(new PickOptions { PickerTitle="Выберите PDF, JPEG или PNG до 2 МБ" }))));
            if (DeviceInfo.Platform==DevicePlatform.Android)
                body.Children.Add(MachinePassportPage.Action("Сделать фото",async ()=>await Attach(await EquipmentQr.Capture())));
        }
        var files=vm.State.Attachments.Where(x=>x.MachineId==machine && x.WorkId==work && x.RepairId==repair).ToArray();
        foreach (var file in files)
        {
            body.Children.Add(new Label { Text=$"{file.Name} · {file.Content.Length/1024m:N0} КБ · {file.Added:dd.MM.yyyy}" });
            body.Children.Add(MachinePassportPage.Action("Открыть файл",()=>Open(file)));
            if (allowRemove) body.Children.Add(MachinePassportPage.Action("Удалить",async ()=>
            {
                if (!await Shell.Current.DisplayAlertAsync("Удаление", $"Удалить вложение «{file.Name}»?", "Удалить", "Отмена")) return;
                await vm.RemoveAttachment(file.Id);
                await Refresh();
            }));
        }
        if (files.Length==0) body.Children.Add(new Label { Text="Вложений пока нет." });
        Content=new ScrollView { Content=body };
    }

    private async Task Attach(FileResult? selected)
    {
        if (selected is null) return;
        await using var stream=await selected.OpenReadAsync();
        byte[] data=await AttachmentFiles.Read(stream);
        await vm.SaveAttachment(new(Guid.NewGuid(),machine,work,repair,selected.FileName,
            AttachmentFiles.MimeType(data),vm.Today,data));
        await Refresh();
    }

    private static async Task Open(Attachment file)
    {
        var path=Path.Combine(FileSystem.CacheDirectory,$"AgroFleet-{file.Id:N}{AttachmentFiles.Extension(file.MimeType)}");
        await File.WriteAllBytesAsync(path,file.Content);
        await Share.Default.RequestAsync(new ShareFileRequest(file.Name,new ShareFile(path,file.MimeType)));
    }
}
