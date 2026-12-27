using k8s.Models;
using TrivyOperator.Dashboard.Application.ScanOnDemand.Options;
using TrivyOperator.Dashboard.Domain.ScanOnDemand.ValueObjects;
using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Shared;
using TrivyOperator.Dashboard.Infrastructure.ScanOnDemand.Kubernetes;

namespace TrivyOperator.Dashboard.Infrastructure.Tests.ScanOnDemand.Kubernetes;

// the scanned image must never run: it is the main container, behind an init container that never ends
public sealed class ScanPodSpecBuilderTests
{
    private const string Image = "registry.example.com/team/app:1.0";
    private static readonly ScanId Id = ScanId.New();

    private static readonly ScanOnDemandOptions Options = new()
    {
        NamespaceName = "scans",
        InitContainerImage = "registry.example.com/pause:1",
    };

    [Fact]
    public void Scanned_image_waits_behind_the_blocking_init_container() => AssertImageNeverRuns(Build(null));

    // the template tries to replace the init container, to add one that ends, and to run a command
    [Fact]
    public void Template_cannot_make_the_scanned_image_run()
    {
        V1Pod template = Template();
        template.Spec.InitContainers =
        [
            new V1Container { Name = "ends", Image = "busybox", Command = ["true",], RestartPolicy = "Always", },
            new V1Container { Name = "other", Image = "busybox", },
        ];
        template.Spec.Containers =
        [
            new V1Container { Name = "app", Image = "busybox", Command = ["sh",], Args = ["-c", "id",], },
            new V1Container { Name = "sidecar", Image = "busybox", },
        ];

        AssertImageNeverRuns(Build(template));
    }

    [Fact]
    public void Command_of_the_init_container_comes_from_the_settings()
    {
        Assert.Null(Build(null).Spec.InitContainers[0].Command);
        Assert.Equal(
            ["tail", "-f", "/dev/null",],
            Build(null, Options with { InitContainerCommand = ["tail", "-f", "/dev/null",], }).Spec.InitContainers[0]
                .Command
        );
    }

    [Fact]
    public void Default_containers_have_no_privileges()
    {
        V1PodSpec spec = Build(null).Spec;

        Assert.True(spec.SecurityContext.RunAsNonRoot);
        Assert.Equal("RuntimeDefault", spec.SecurityContext.SeccompProfile.Type);
        Assert.All(
            spec.InitContainers.Concat(spec.Containers),
            x =>
            {
                Assert.False(x.SecurityContext.AllowPrivilegeEscalation);
                Assert.True(x.SecurityContext.ReadOnlyRootFilesystem);
                Assert.Equal(["ALL",], x.SecurityContext.Capabilities.Drop);
                Assert.NotEmpty(x.Resources.Limits);
            }
        );
    }

    [Fact]
    public void Template_cannot_change_what_the_app_owns()
    {
        V1Pod template = Template();
        template.Metadata = new V1ObjectMeta
        {
            Name = "other",
            NamespaceProperty = "kube-system",
            GenerateName = "other-",
            Labels = new Dictionary<string, string>
            {
                ["team"] = "a",
                [ScanPodLabels.ScanId] = "other",
            },
        };
        template.Spec.RestartPolicy = "Always";
        template.Spec.AutomountServiceAccountToken = true;
        template.Spec.ActiveDeadlineSeconds = null;

        V1Pod pod = Build(template);

        Assert.Equal(ScanPodLabels.PodName(Id), pod.Metadata.Name);
        Assert.Equal("scans", pod.Metadata.NamespaceProperty);
        Assert.Null(pod.Metadata.GenerateName);
        Assert.Equal(Id.Value, pod.Metadata.Labels[ScanPodLabels.ScanId]);
        Assert.Equal(ScanPodLabels.ManagedByValue, pod.Metadata.Labels[ScanPodLabels.ManagedBy]);
        Assert.Equal("a", pod.Metadata.Labels["team"]);
        Assert.Equal("Never", pod.Spec.RestartPolicy);
        Assert.False(pod.Spec.AutomountServiceAccountToken);
    }

    [Fact]
    public void Rest_of_the_template_is_kept()
    {
        V1Pod template = Template();
        template.Spec.NodeSelector = new Dictionary<string, string> { ["pool"] = "scans", };
        template.Spec.Containers =
        [
            new V1Container { Name = "app", SecurityContext = new V1SecurityContext { RunAsUser = 1000, }, },
        ];

        V1PodSpec spec = Build(template).Spec;

        Assert.Equal("scans", spec.NodeSelector["pool"]);
        Assert.Equal(1000, spec.Containers[0].SecurityContext.RunAsUser);
        // no defaults over a template: the platform fills what is missing
        Assert.Null(spec.InitContainers[0].SecurityContext);
        Assert.Null(spec.Containers[0].Resources);
    }

    // the kubelet ends the pod when the app is gone, but never before the app itself would
    [Fact]
    public void Deadline_is_after_the_timeout_and_the_grace_period() => Assert.True(
        Build(null, Options with { ScanTimeoutSeconds = 600, ReportsGracePeriodSeconds = 60, }).Spec
            .ActiveDeadlineSeconds > 660
    );

    [Fact]
    public void Account_and_pull_secret_of_the_settings_win_over_the_template()
    {
        V1Pod template = Template();
        template.Spec.ServiceAccountName = "template";
        template.Spec.ImagePullSecrets = [new V1LocalObjectReference { Name = "template", },];

        V1PodSpec fromTemplate = Build(template).Spec;
        Assert.Equal("template", fromTemplate.ServiceAccountName);
        Assert.Equal("template", Assert.Single(fromTemplate.ImagePullSecrets).Name);

        V1PodSpec fromSettings = Build(
                template,
                Options with { ServiceAccountName = " scanner ", ImagePullSecretName = " pull ", }
            )
            .Spec;
        Assert.Equal("scanner", fromSettings.ServiceAccountName);
        Assert.Equal("pull", Assert.Single(fromSettings.ImagePullSecrets).Name);
    }

    private static void AssertImageNeverRuns(V1Pod pod)
    {
        V1Container init = Assert.Single(pod.Spec.InitContainers);
        Assert.Equal(ScanPodLabels.InitContainerName, init.Name);
        Assert.Equal("registry.example.com/pause:1", init.Image);
        Assert.Null(init.Command);
        Assert.Null(init.Args);
        // a restartable init container (a sidecar) does not block
        Assert.Null(init.RestartPolicy);

        V1Container target = Assert.Single(pod.Spec.Containers);
        Assert.Equal(ScanPodLabels.TargetContainerName, target.Name);
        Assert.Equal(Image, target.Image);
        Assert.Null(target.Command);
        Assert.Null(target.Args);
    }

    private static V1Pod Template() => new() { Spec = new V1PodSpec(), };

    private static V1Pod Build(V1Pod? template, ScanOnDemandOptions? options = null)
    {
        Assert.True(ImageReference.TryParse(Image, out ImageReference? image, out _));

        return ScanPodSpecBuilder.Build(template, Id, image, options ?? Options);
    }
}